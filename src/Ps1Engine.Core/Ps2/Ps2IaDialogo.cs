using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Ps1Engine.Core.Ps2;

public sealed class TransicaoIaPs2
{
    public string Condicao { get; set; } = "viu_jogador"; // viu_jogador | ouviu_som | dist_menor | dist_maior | hp_abaixo | tempo_estado | flag_true | flag_false
    public string Parametro { get; set; } = "";
    public float Valor { get; set; }
    public string Destino { get; set; } = "";
}

public sealed class EstadoIaPs2
{
    public string Id { get; set; } = "";
    public string Comportamento { get; set; } = "patrulha"; // parado | patrulha | investigar_som | alerta | perseguir | cobertura | atacar | fugir
    public float Velocidade { get; set; } = 1.8f;
    public float VisaoMetros { get; set; } = 12f;
    public float AlcanceAtaque { get; set; } = 2.0f;
    public string AoEntrarLua { get; set; } = "";
    public List<TransicaoIaPs2> Transicoes { get; set; } = [];
}

public sealed class MaquinaIaPs2
{
    public string Nome { get; set; } = "guarda";
    public string EstadoInicial { get; set; } = "patrulha";
    public List<EstadoIaPs2> Estados { get; set; } = [];
}

public sealed class EscolhaDialogoPs2
{
    public string Texto { get; set; } = "";
    public string Destino { get; set; } = "";
    public string CondicaoFlag { get; set; } = "";
    public string DefinirFlag { get; set; } = "";
    public string AcaoLua { get; set; } = "";
}

public sealed class NoDialogoPs2
{
    public string Id { get; set; } = "";
    public string Falante { get; set; } = "";
    public string Texto { get; set; } = "";
    public int Velocidade { get; set; } = 1;
    public string CondicaoFlag { get; set; } = "";
    public string DefinirFlag { get; set; } = "";
    public string AcaoLua { get; set; } = "";
    public string Proximo { get; set; } = "";
    public List<EscolhaDialogoPs2> Escolhas { get; set; } = [];
}

public sealed class ArvoreDialogoPs2
{
    public string Nome { get; set; } = "conversa";
    public string NoInicial { get; set; } = "inicio";
    public List<NoDialogoPs2> Nos { get; set; } = [];
}

/// <summary>
/// Compilador data-driven de Máquinas de Estado (FSM) para IA/NPCs e Árvores de Diálogo Ramificadas no PS2.
/// Gera Lua determinístico zero-alocação compatível com <c>entidade.c</c>, <c>dialogo.c</c> (até 4 escolhas),
/// <c>ps2.som_oclusao</c> (audição acústica real) e <c>ps2.sombra_mapa_testar_ponto</c> (furtividade na sombra).
/// </summary>
public static class Ps2IaDialogo
{
    public const int MaxEscolhasDialogo = 4; // DIALOGO_OPCOES em dialogo.h

    private static readonly JsonSerializerOptions s_json = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private static string LuaStr(string? s)
    {
        string v = (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", "\\n");
        return $"\"{v}\"";
    }

    private static string Slug(string? s)
    {
        var sb = new StringBuilder();
        foreach (char c in (s ?? "id").Trim())
            sb.Append(char.IsAsciiLetterOrDigit(c) || c == '_' ? char.ToLowerInvariant(c) : '_');
        if (sb.Length == 0 || char.IsAsciiDigit(sb[0])) sb.Insert(0, "n_");
        return sb.ToString();
    }

    public static List<string> ValidarFsm(MaquinaIaPs2 fsm)
    {
        var erros = new List<string>();
        if (fsm.Estados.Count == 0)
        {
            erros.Add($"FSM '{fsm.Nome}': nenhum estado definido.");
            return erros;
        }
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (EstadoIaPs2 e in fsm.Estados)
        {
            if (string.IsNullOrWhiteSpace(e.Id)) erros.Add($"FSM '{fsm.Nome}': estado sem ID.");
            else if (!ids.Add(e.Id)) erros.Add($"FSM '{fsm.Nome}': estado duplicado '{e.Id}'.");
        }
        if (!ids.Contains(fsm.EstadoInicial))
            erros.Add($"FSM '{fsm.Nome}': estado inicial '{fsm.EstadoInicial}' não existe.");

        foreach (EstadoIaPs2 e in fsm.Estados)
            foreach (TransicaoIaPs2 t in e.Transicoes)
                if (!ids.Contains(t.Destino))
                    erros.Add($"FSM '{fsm.Nome}': transição de '{e.Id}' aponta para destino inexistente '{t.Destino}'.");

        // BFS de alcançabilidade a partir do estado inicial
        var alc = new HashSet<string>(StringComparer.Ordinal);
        if (ids.Contains(fsm.EstadoInicial))
        {
            var fila = new Queue<string>();
            fila.Enqueue(fsm.EstadoInicial);
            alc.Add(fsm.EstadoInicial);
            while (fila.Count > 0)
            {
                string cur = fila.Dequeue();
                EstadoIaPs2? st = fsm.Estados.FirstOrDefault(x => x.Id == cur);
                if (st == null) continue;
                foreach (TransicaoIaPs2 t in st.Transicoes)
                    if (ids.Contains(t.Destino) && alc.Add(t.Destino))
                        fila.Enqueue(t.Destino);
            }
            foreach (string id in ids)
                if (!alc.Contains(id))
                    erros.Add($"FSM '{fsm.Nome}': estado inalcançável '{id}'.");
        }
        return erros;
    }

    public static List<string> ValidarDialogo(ArvoreDialogoPs2 arv)
    {
        var erros = new List<string>();
        if (arv.Nos.Count == 0)
        {
            erros.Add($"Diálogo '{arv.Nome}': nenhum nó definido.");
            return erros;
        }
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (NoDialogoPs2 n in arv.Nos)
        {
            if (string.IsNullOrWhiteSpace(n.Id)) erros.Add($"Diálogo '{arv.Nome}': nó sem ID.");
            else if (!ids.Add(n.Id)) erros.Add($"Diálogo '{arv.Nome}': nó duplicado '{n.Id}'.");
            if (n.Escolhas.Count > MaxEscolhasDialogo)
                erros.Add($"Diálogo '{arv.Nome}': nó '{n.Id}' tem {n.Escolhas.Count} escolhas (máximo do PS2: {MaxEscolhasDialogo}).");
        }
        if (!ids.Contains(arv.NoInicial))
            erros.Add($"Diálogo '{arv.Nome}': nó inicial '{arv.NoInicial}' não existe.");

        foreach (NoDialogoPs2 n in arv.Nos)
        {
            if (!string.IsNullOrWhiteSpace(n.Proximo) && !ids.Contains(n.Proximo))
                erros.Add($"Diálogo '{arv.Nome}': nó '{n.Id}' aponta para próximo inexistente '{n.Proximo}'.");
            foreach (EscolhaDialogoPs2 esc in n.Escolhas)
                if (!string.IsNullOrWhiteSpace(esc.Destino) && !ids.Contains(esc.Destino))
                    erros.Add($"Diálogo '{arv.Nome}': escolha '{esc.Texto}' em '{n.Id}' aponta para nó inexistente '{esc.Destino}'.");
        }
        return erros;
    }

    public static string CompilarFsmLua(MaquinaIaPs2 fsm)
    {
        var inv = CultureInfo.InvariantCulture;
        string fn = Slug(fsm.Nome);
        var sb = new StringBuilder();
        sb.AppendLine(inv, $"-- AUTO-GERADO (Ps2IaDialogo): FSM de IA '{fsm.Nome}'");
        sb.AppendLine(inv, $"IA_FSM_{fn} = IA_FSM_{fn} or {{}}");
        sb.AppendLine(inv, $"function IA_FSM_{fn}.criar(ent_id)");
        sb.AppendLine(inv, $"  return {{ id = ent_id, estado = {LuaStr(fsm.EstadoInicial)}, tempo = 0, entrou = false }}");
        sb.AppendLine("end");
        sb.AppendLine(inv, $"function IA_FSM_{fn}.passo(ctx, px, py, pz, flags)");
        sb.AppendLine("  flags = flags or {}");
        sb.AppendLine("  local ex, ey, ez, hp, dist = 0, 0, 0, 100, 999");
        sb.AppendLine("  local info = ps2.entidade_info and ps2.entidade_info(ctx.id)");
        sb.AppendLine("  if type(info) == 'table' then");
        sb.AppendLine("    ex, ey, ez, hp = info.x or 0, info.y or 0, info.z or 0, info.hp or 100");
        sb.AppendLine("    local dx, dz = px - ex, pz - ez");
        sb.AppendLine("    dist = math.sqrt(dx * dx + dz * dz)");
        sb.AppendLine("  end");
        sb.AppendLine("  local ganho_som = 1.0");
        sb.AppendLine("  if ps2.som_oclusao then ganho_som = ps2.som_oclusao(ex, ey + 1.4, ez, px, py + 1.0, pz) end");
        sb.AppendLine("  local luz_jog = 1.0");
        sb.AppendLine("  if ps2.sombra_mapa_testar_ponto then luz_jog = ps2.sombra_mapa_testar_ponto(px, py, pz) end");
        sb.AppendLine("  ctx.tempo = ctx.tempo + 1");

        bool first = true;
        foreach (EstadoIaPs2 e in fsm.Estados)
        {
            sb.AppendLine(inv, $"  {(first ? "if" : "elseif")} ctx.estado == {LuaStr(e.Id)} then");
            first = false;
            sb.AppendLine("    if not ctx.entrou then");
            sb.AppendLine("      ctx.entrou = true");
            sb.AppendLine(inv, $"      if ps2.entidade_config then ps2.entidade_config(ctx.id, {e.VisaoMetros:0.##}, {e.AlcanceAtaque:0.##}, {e.Velocidade:0.##}) end");
            if (!string.IsNullOrWhiteSpace(e.AoEntrarLua))
                sb.AppendLine("      " + e.AoEntrarLua.Trim());
            sb.AppendLine("    end");
            foreach (TransicaoIaPs2 t in e.Transicoes)
            {
                string cond = t.Condicao switch
                {
                    "viu_jogador" => string.Create(inv, $"dist <= {e.VisaoMetros:0.##} * (0.45 + 0.55 * luz_jog)"),
                    "ouviu_som" => string.Create(inv, $"ganho_som >= {(t.Valor > 0f ? t.Valor : 0.35f):0.##} and dist <= {e.VisaoMetros:0.##}"),
                    "dist_menor" => string.Create(inv, $"dist < {t.Valor:0.##}"),
                    "dist_maior" => string.Create(inv, $"dist > {t.Valor:0.##}"),
                    "hp_abaixo" => string.Create(inv, $"hp < {t.Valor:0.##}"),
                    "tempo_estado" => string.Create(inv, $"ctx.tempo >= {(int)MathF.Max(1f, t.Valor)}"),
                    "flag_true" => $"flags[{LuaStr(t.Parametro)}] == true",
                    "flag_false" => $"not flags[{LuaStr(t.Parametro)}]",
                    _ => "false"
                };
                sb.AppendLine(inv, $"    if {cond} then ctx.estado = {LuaStr(t.Destino)}; ctx.tempo = 0; ctx.entrou = false; return ctx.estado end");
            }
        }
        if (!first) sb.AppendLine("  end");
        sb.AppendLine("  return ctx.estado");
        sb.AppendLine("end");
        return sb.ToString();
    }

    public static string CompilarDialogoLua(ArvoreDialogoPs2 arv)
    {
        var inv = CultureInfo.InvariantCulture;
        string fn = Slug(arv.Nome);
        var sb = new StringBuilder();
        sb.AppendLine(inv, $"-- AUTO-GERADO (Ps2IaDialogo): Árvore de diálogo '{arv.Nome}'");
        sb.AppendLine(inv, $"DIALOGO_{fn} = DIALOGO_{fn} or {{ no_atual = nil, flags = {{}}, nos = {{}} }}");
        foreach (NoDialogoPs2 n in arv.Nos)
        {
            sb.AppendLine(inv, $"DIALOGO_{fn}.nos[{LuaStr(n.Id)}] = {{");
            sb.AppendLine(inv, $"  falante = {LuaStr(n.Falante)}, texto = {LuaStr(n.Texto)}, vel = {Math.Clamp(n.Velocidade, 1, 4)},");
            if (!string.IsNullOrWhiteSpace(n.CondicaoFlag)) sb.AppendLine(inv, $"  cond = {LuaStr(n.CondicaoFlag)},");
            if (!string.IsNullOrWhiteSpace(n.DefinirFlag)) sb.AppendLine(inv, $"  set = {LuaStr(n.DefinirFlag)},");
            if (!string.IsNullOrWhiteSpace(n.Proximo)) sb.AppendLine(inv, $"  prox = {LuaStr(n.Proximo)},");
            if (!string.IsNullOrWhiteSpace(n.AcaoLua)) sb.AppendLine(inv, $"  acao = function() {n.AcaoLua.Trim()} end,");
            sb.AppendLine("  escolhas = {");
            foreach (EscolhaDialogoPs2 esc in n.Escolhas.Take(MaxEscolhasDialogo))
            {
                sb.Append(inv, $"    {{ texto = {LuaStr(esc.Texto)}, dest = {LuaStr(esc.Destino)}");
                if (!string.IsNullOrWhiteSpace(esc.CondicaoFlag)) sb.Append(inv, $", cond = {LuaStr(esc.CondicaoFlag)}");
                if (!string.IsNullOrWhiteSpace(esc.DefinirFlag)) sb.Append(inv, $", set = {LuaStr(esc.DefinirFlag)}");
                if (!string.IsNullOrWhiteSpace(esc.AcaoLua)) sb.Append(inv, $", acao = function() {esc.AcaoLua.Trim()} end");
                sb.AppendLine(" },");
            }
            sb.AppendLine("  }");
            sb.AppendLine("}");
        }
        sb.AppendLine(inv, $"function DIALOGO_{fn}.abrir(id)");
        sb.AppendLine(inv, $"  id = id or {LuaStr(arv.NoInicial)}");
        sb.AppendLine(inv, $"  local n = DIALOGO_{fn}.nos[id]");
        sb.AppendLine("  if not n then return false end");
        sb.AppendLine(inv, $"  if n.cond and not DIALOGO_{fn}.flags[n.cond] then return false end");
        sb.AppendLine(inv, $"  DIALOGO_{fn}.no_atual = id");
        sb.AppendLine(inv, $"  if n.set then DIALOGO_{fn}.flags[n.set] = true end");
        sb.AppendLine("  if n.acao then n.acao() end");
        sb.AppendLine("  if #n.escolhas > 0 then");
        sb.AppendLine("    local ops = {}");
        sb.AppendLine("    for i = 1, #n.escolhas do");
        sb.AppendLine(inv, $"      local e = n.escolhas[i]; if not e.cond or DIALOGO_{fn}.flags[e.cond] then ops[#ops + 1] = e.texto end");
        sb.AppendLine("    end");
        sb.AppendLine("    ps2.dialogo(n.falante, n.texto, n.vel, ops)");
        sb.AppendLine("  else");
        sb.AppendLine("    ps2.dialogo(n.falante, n.texto, n.vel)");
        sb.AppendLine("  end");
        sb.AppendLine("  return true");
        sb.AppendLine("end");
        sb.AppendLine(inv, $"function DIALOGO_{fn}.ao_fechar(escolha)");
        sb.AppendLine(inv, $"  local id = DIALOGO_{fn}.no_atual");
        sb.AppendLine("  if not id then return false end");
        sb.AppendLine(inv, $"  local n = DIALOGO_{fn}.nos[id]");
        sb.AppendLine(inv, $"  DIALOGO_{fn}.no_atual = nil");
        sb.AppendLine("  if not n then return false end");
        sb.AppendLine("  if escolha and escolha > 0 and #n.escolhas > 0 then");
        sb.AppendLine("    local vis = {}");
        sb.AppendLine("    for i = 1, #n.escolhas do");
        sb.AppendLine(inv, $"      local e = n.escolhas[i]; if not e.cond or DIALOGO_{fn}.flags[e.cond] then vis[#vis + 1] = e end");
        sb.AppendLine("    end");
        sb.AppendLine("    local e = vis[escolha]");
        sb.AppendLine("    if e then");
        sb.AppendLine(inv, $"      if e.set then DIALOGO_{fn}.flags[e.set] = true end");
        sb.AppendLine("      if e.acao then e.acao() end");
        sb.AppendLine(inv, $"      if e.dest and e.dest ~= '' then return DIALOGO_{fn}.abrir(e.dest) end");
        sb.AppendLine("    end");
        sb.AppendLine("  elseif n.prox and n.prox ~= '' then");
        sb.AppendLine(inv, $"    return DIALOGO_{fn}.abrir(n.prox)");
        sb.AppendLine("  end");
        sb.AppendLine("  return false");
        sb.AppendLine("end");
        return sb.ToString();
    }

    public static MaquinaIaPs2 ExemploFsmStealth() => new()
    {
        Nome = "guarda_noir",
        EstadoInicial = "patrulha",
        Estados =
        [
            new EstadoIaPs2
            {
                Id = "patrulha", Comportamento = "patrulha", Velocidade = 1.6f, VisaoMetros = 11f, AlcanceAtaque = 2f,
                Transicoes =
                [
                    new TransicaoIaPs2 { Condicao = "ouviu_som", Valor = 0.40f, Destino = "investigar" },
                    new TransicaoIaPs2 { Condicao = "viu_jogador", Destino = "perseguir" },
                ]
            },
            new EstadoIaPs2
            {
                Id = "investigar", Comportamento = "investigar_som", Velocidade = 2.0f, VisaoMetros = 12f,
                Transicoes =
                [
                    new TransicaoIaPs2 { Condicao = "viu_jogador", Destino = "perseguir" },
                    new TransicaoIaPs2 { Condicao = "tempo_estado", Valor = 240, Destino = "patrulha" },
                ]
            },
            new EstadoIaPs2
            {
                Id = "perseguir", Comportamento = "perseguir", Velocidade = 3.2f, VisaoMetros = 14f, AlcanceAtaque = 2.0f,
                Transicoes =
                [
                    new TransicaoIaPs2 { Condicao = "dist_menor", Valor = 2.0f, Destino = "atacar" },
                    new TransicaoIaPs2 { Condicao = "hp_abaixo", Valor = 25f, Destino = "fugir" },
                    new TransicaoIaPs2 { Condicao = "dist_maior", Valor = 18f, Destino = "investigar" },
                ]
            },
            new EstadoIaPs2
            {
                Id = "atacar", Comportamento = "atacar", Velocidade = 2.2f, VisaoMetros = 14f, AlcanceAtaque = 2.0f,
                Transicoes =
                [
                    new TransicaoIaPs2 { Condicao = "dist_maior", Valor = 2.6f, Destino = "perseguir" },
                    new TransicaoIaPs2 { Condicao = "hp_abaixo", Valor = 25f, Destino = "fugir" },
                ]
            },
            new EstadoIaPs2
            {
                Id = "fugir", Comportamento = "fugir", Velocidade = 3.5f, VisaoMetros = 10f,
                Transicoes =
                [
                    new TransicaoIaPs2 { Condicao = "dist_maior", Valor = 16f, Destino = "patrulha" },
                ]
            }
        ]
    };

    public static ArvoreDialogoPs2 ExemploDialogo() => new()
    {
        Nome = "informante",
        NoInicial = "inicio",
        Nos =
        [
            new NoDialogoPs2
            {
                Id = "inicio", Falante = "Informante",
                Texto = "A porta do galpao esta trancada. Como voce quer entrar?",
                Escolhas =
                [
                    new EscolhaDialogoPs2 { Texto = "Pedir a chave", Destino = "chave", DefinirFlag = "tem_chave_galpao" },
                    new EscolhaDialogoPs2 { Texto = "Ir pelos fundos", Destino = "fundos" },
                ]
            },
            new NoDialogoPs2
            {
                Id = "chave", Falante = "Informante",
                Texto = "Pegue. Cuidado com o guarda — a parede grossa abafa passos.",
                DefinirFlag = "avisado_guarda"
            },
            new NoDialogoPs2
            {
                Id = "fundos", Falante = "Informante",
                Texto = "As sombras dos postes escondem voce. Use o silencio."
            }
        ]
    };

    public static string SerializarFsmJson(MaquinaIaPs2 fsm) => JsonSerializer.Serialize(fsm, s_json);
    public static string SerializarDialogoJson(ArvoreDialogoPs2 arv) => JsonSerializer.Serialize(arv, s_json);
}
