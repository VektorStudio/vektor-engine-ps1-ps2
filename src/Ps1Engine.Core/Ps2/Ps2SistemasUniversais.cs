using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ps1Engine.Core.Scripting;

namespace Ps1Engine.Core.Ps2;

public sealed class Ps2Ceu24hConfig
{
    public bool Ativo { get; set; }
    public double HoraInicial { get; set; } = 6.0;
    public double DuracaoDiaSegundos { get; set; } = 180.0;
}

public sealed class Ps2FlipbookConfig
{
    public bool Ativo { get; set; }
    public int Atlas { get; set; }
    public int Colunas { get; set; } = 4;
    public int Linhas { get; set; } = 2;
    public int QuadroInicial { get; set; } = 1;
    public int TotalQuadros { get; set; } = 8;
}

public sealed class Ps2TentaculoDef
{
    public string Nome { get; set; } = "tentaculo";
    public double X { get; set; }
    public double Y { get; set; }
    public double Z { get; set; }
    public double Comprimento { get; set; } = 4.0;
    public int Segmentos { get; set; } = 10;
    public int Modo { get; set; } // 0=Sway, 1=Lunge, 2=Curl, 3=Raise, 4=Whip
}

public sealed class Ps2CaixaEmpurravelDef
{
    public double X { get; set; }
    public double Y { get; set; }
    public double Z { get; set; }
    public double MeiaLargura { get; set; } = 0.5;
    public double PlacaX { get; set; } = 3.0;
    public double PlacaZ { get; set; }
    public int Sinal { get; set; } = 1;
}

public sealed class Ps2PlataformaMovelDef
{
    public double X0 { get; set; }
    public double Y0 { get; set; }
    public double Z0 { get; set; }
    public double X1 { get; set; }
    public double Y1 { get; set; } = 4.0;
    public double Z1 { get; set; }
    public double MeiaLargura { get; set; } = 1.2;
    public double Velocidade { get; set; } = 2.0;
}

public sealed class Ps2EscadaDef
{
    public double X { get; set; }
    public double Z { get; set; }
    public double YBase { get; set; }
    public double YTopo { get; set; } = 4.0;
    public double Raio { get; set; } = 0.8;
}

public sealed class Ps2AguaNadoDef
{
    public double MinX { get; set; } = -4.0;
    public double MaxX { get; set; } = 4.0;
    public double MinZ { get; set; } = -4.0;
    public double MaxZ { get; set; } = 4.0;
    public double PisoY { get; set; } = -2.0;
    public double SuperficieY { get; set; } = 1.0;
}

public sealed class Ps2FisicaMundoDef
{
    public List<Ps2CaixaEmpurravelDef> Caixas { get; set; } = [];
    public List<Ps2PlataformaMovelDef> Plataformas { get; set; } = [];
    public List<Ps2EscadaDef> Escadas { get; set; } = [];
    public List<Ps2AguaNadoDef> Aguas { get; set; } = [];
}

public sealed class Ps2EnigmaDef
{
    public string Id { get; set; } = "cofre1";
    public int Tipo { get; set; } // 0=Cofre, 1=Tubos, 2=Sequencia, 3=Deslize, 4=Genius, 5=Senha, 6=Anagrama
    public string Titulo { get; set; } = "ENIGMA";
    public string Dados { get; set; } = "123";
    public string Dica { get; set; } = "Observe o ambiente";
    public int AtlasTim2 { get; set; } = -1;
}

public sealed class Ps2ArmaDef
{
    public string Nome { get; set; } = "ESPADA";
    public int Tipo { get; set; } // 0=Espada, 1=Pistola, 2=Rifle, 3=Lanca, 4=Arco
    public int Dano { get; set; } = 25;
    public double Alcance { get; set; } = 2.2;
    public double RecargaSegundos { get; set; } = 0.35;
    public int MunicaoItem { get; set; } = -1;
}

public sealed class Ps2LojaItemDef
{
    public string Nome { get; set; } = "POCAO";
    public int ItemId { get; set; } = 1;
    public int Preco { get; set; } = 50;
}

public sealed class Ps2BatalhaTurnoDef
{
    public string Id { get; set; } = "encontro1";
    public string Inimigo { get; set; } = "SENTINELA";
    public int Hp { get; set; } = 80;
    public int Ataque { get; set; } = 12;
}

public sealed class Ps2HudLayoutConfig
{
    public int VidaX { get; set; } = 24;
    public int VidaY { get; set; } = 24;
    public int Estilo { get; set; } // 0=Barra, 1=Segmentos, 2=ECG, 3=Orbe
    public bool MostrarMinimapa { get; set; } = true;
    public int MinimapX { get; set; } = 524;
    public int MinimapY { get; set; } = 20;
    public int MinimapTam { get; set; } = 96;
    public bool MostrarRpg { get; set; } = true;
    public bool MostrarO2 { get; set; } = true;
    public bool MostrarRelogio { get; set; } = true;
}

public sealed class Ps2SistemasDoc
{
    public int Versao { get; set; } = 1;
    public Ps2Ceu24hConfig Ceu24h { get; set; } = new();
    public Ps2FlipbookConfig Flipbook { get; set; } = new();
    public List<Ps2TentaculoDef> Tentaculos { get; set; } = [];
    public Ps2FisicaMundoDef FisicaMundo { get; set; } = new();
    public List<Ps2EnigmaDef> Enigmas { get; set; } = [];
    public List<Ps2ArmaDef> Arsenal { get; set; } = [];
    public List<Ps2LojaItemDef> Loja { get; set; } = [];
    public List<Ps2BatalhaTurnoDef> Batalhas { get; set; } = [];
    public Ps2HudLayoutConfig Hud { get; set; } = new();
    public List<NoDialogo> Dialogos { get; set; } = [];
}

/// <summary>
/// Persiste <c>sistemas_ps2.json</c> e gera <c>scripts/sistemas_ps2_gerado.lua</c> para o runtime PS2.
/// </summary>
public static class Ps2SistemasUniversais
{
    public const string ArquivoJson = "sistemas_ps2.json";
    public const string ModuloLua = "sistemas_ps2_gerado";
    public const string ArquivoLua = ModuloLua + ".lua";

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static string CaminhoJson(string projeto) => Path.Combine(projeto, ArquivoJson);

    public static Ps2SistemasDoc Carregar(string projeto)
    {
        string p = CaminhoJson(projeto);
        if (!File.Exists(p)) return new Ps2SistemasDoc();
        Ps2SistemasDoc doc = JsonSerializer.Deserialize<Ps2SistemasDoc>(File.ReadAllText(p), Json) ?? new Ps2SistemasDoc();
        doc.Ceu24h ??= new();
        doc.Flipbook ??= new();
        doc.Tentaculos ??= [];
        doc.FisicaMundo ??= new();
        doc.FisicaMundo.Caixas ??= [];
        doc.FisicaMundo.Plataformas ??= [];
        doc.FisicaMundo.Escadas ??= [];
        doc.FisicaMundo.Aguas ??= [];
        doc.Enigmas ??= [];
        doc.Arsenal ??= [];
        doc.Loja ??= [];
        doc.Batalhas ??= [];
        doc.Hud ??= new();
        doc.Dialogos ??= [];
        return doc;
    }

    public static string Serializar(Ps2SistemasDoc doc) => JsonSerializer.Serialize(doc, Json);

    public static (string Json, string Lua) Salvar(string projeto, Ps2SistemasDoc doc)
    {
        string jsonPath = CaminhoJson(projeto);
        Directory.CreateDirectory(projeto);
        File.WriteAllText(jsonPath, Serializar(doc), new UTF8Encoding(false));

        string luaPath = Path.Combine(projeto, "scripts", ArquivoLua);
        Directory.CreateDirectory(Path.GetDirectoryName(luaPath)!);
        File.WriteAllText(luaPath, GerarLua(doc), new UTF8Encoding(false));
        return (jsonPath, luaPath);
    }

    private static string N(double v)
    {
        string s = Math.Round(v, 4).ToString("0.####", CultureInfo.InvariantCulture);
        return s == "-0" ? "0" : s;
    }

    private static string Str(string? s) =>
        "\"" + (s ?? "").Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal).Replace("\r", "", StringComparison.Ordinal) + "\"";

    private static string LimparId(string? id, string fallback)
    {
        var sb = new StringBuilder();
        foreach (char c in id ?? "")
        {
            if (char.IsAsciiLetterOrDigit(c) || c == '_') sb.Append(c);
        }
        return sb.Length > 0 ? sb.ToString() : fallback;
    }

    public static string GerarLua(Ps2SistemasDoc d)
    {
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.Append("-- AUTO-GERADO pelo Studio (Sistemas Universais PS2) a partir de sistemas_ps2.json.\n");
        sb.Append("-- No jogo.lua:\n--   local sis = require(\"sistemas_ps2_gerado\")\n--   sis.iniciar()\n");
        sb.Append("local M = { enigmas = {}, batalhas = {}, dialogos = {}, tentaculos = {} }\n\n");

        sb.Append("function M.iniciar()\n");
        Ps2HudLayoutConfig h = d.Hud ?? new();
        sb.Append(ci, $"  ps2.hud_layout({h.VidaX}, {h.VidaY}, {h.Estilo}, {(h.MostrarMinimapa ? "true" : "false")}, {h.MinimapX}, {h.MinimapY}, {h.MinimapTam}, {(h.MostrarRpg ? "true" : "false")}, {(h.MostrarO2 ? "true" : "false")}, {(h.MostrarRelogio ? "true" : "false")})\n");

        if (d.Ceu24h?.Ativo == true)
            sb.Append(ci, $"  ps2.ceu_ciclo({N(d.Ceu24h.HoraInicial)}, {N(d.Ceu24h.DuracaoDiaSegundos)})\n");

        if (d.Flipbook?.Ativo == true)
            sb.Append(ci, $"  ps2.particulas_flip({d.Flipbook.Atlas}, {d.Flipbook.Colunas}, {d.Flipbook.Linhas}, {d.Flipbook.QuadroInicial}, {d.Flipbook.TotalQuadros})\n");

        foreach (Ps2TentaculoDef t in d.Tentaculos)
        {
            string nome = Str(t.Nome);
            sb.Append(ci, $"  M.tentaculos[{nome}] = ps2.tentaculo({N(t.X)}, {N(t.Y)}, {N(t.Z)}, {N(t.Comprimento)}, {t.Segmentos}, {t.Modo})\n");
        }

        if (d.FisicaMundo != null)
        {
            foreach (Ps2CaixaEmpurravelDef c in d.FisicaMundo.Caixas)
                sb.Append(ci, $"  ps2.caixa_empurravel({N(c.X)}, {N(c.Y)}, {N(c.Z)}, {N(c.MeiaLargura)}, {N(c.PlacaX)}, {N(c.PlacaZ)}, {c.Sinal})\n");
            foreach (Ps2PlataformaMovelDef p in d.FisicaMundo.Plataformas)
                sb.Append(ci, $"  ps2.plataforma_movel({N(p.X0)}, {N(p.Y0)}, {N(p.Z0)}, {N(p.X1)}, {N(p.Y1)}, {N(p.Z1)}, {N(p.MeiaLargura)}, {N(p.Velocidade)})\n");
            foreach (Ps2EscadaDef e in d.FisicaMundo.Escadas)
                sb.Append(ci, $"  ps2.escada({N(e.X)}, {N(e.Z)}, {N(e.YBase)}, {N(e.YTopo)}, {N(e.Raio)})\n");
            foreach (Ps2AguaNadoDef a in d.FisicaMundo.Aguas)
                sb.Append(ci, $"  ps2.agua_nado({N(a.MinX)}, {N(a.MaxX)}, {N(a.MinZ)}, {N(a.MaxZ)}, {N(a.PisoY)}, {N(a.SuperficieY)})\n");
        }

        foreach (Ps2ArmaDef a in d.Arsenal)
            sb.Append(ci, $"  ps2.arma_registrar({Str(a.Nome)}, {a.Tipo}, {a.Dano}, {N(a.Alcance)}, {N(a.RecargaSegundos)}, {a.MunicaoItem})\n");

        if (d.Loja.Count > 0)
        {
            sb.Append("  ps2.loja_limpar()\n");
            foreach (Ps2LojaItemDef it in d.Loja)
                sb.Append(ci, $"  ps2.loja_item({Str(it.Nome)}, {it.ItemId}, {it.Preco})\n");
        }
        sb.Append("end\n\n");

        foreach (Ps2EnigmaDef en in d.Enigmas)
        {
            string eid = LimparId(en.Id, "enigma");
            sb.Append(ci, $"M.enigmas[{Str(eid)}] = function()\n");
            sb.Append(ci, $"  return ps2.enigma_abrir({en.Tipo}, {Str(en.Titulo)}, {Str(en.Dados)}, {Str(en.Dica)}, {en.AtlasTim2})\n");
            sb.Append("end\n\n");
        }

        foreach (Ps2BatalhaTurnoDef b in d.Batalhas)
        {
            string bid = LimparId(b.Id, "batalha");
            sb.Append(ci, $"M.batalhas[{Str(bid)}] = function()\n");
            sb.Append(ci, $"  return ps2.batalha_turno({Str(b.Inimigo)}, {b.Hp}, {b.Ataque})\n");
            sb.Append("end\n\n");
        }

        foreach (NoDialogo no in d.Dialogos)
        {
            sb.Append(ci, $"M.dialogos[{no.Id}] = function()\n");
            if (!string.IsNullOrWhiteSpace(no.SomId))
                sb.Append(ci, $"  ps2.voz({Str(no.SomId)})\n");
            string fala = no.Linhas.Count > 0 ? string.Join(" ", no.Linhas) : "...";
            if (no.Opcoes.Count > 0)
            {
                string ops = string.Join(", ", no.Opcoes.Select(o => Str(o.Texto)));
                sb.Append(ci, $"  ps2.dialogo({Str(no.Falante + ": " + fala)}, {{ {ops} }})\n");
            }
            else
            {
                sb.Append(ci, $"  ps2.dialogo({Str(no.Falante + ": " + fala)})\n");
            }
            sb.Append("end\n\n");
        }

        sb.Append("return M\n");
        return sb.ToString();
    }
}
