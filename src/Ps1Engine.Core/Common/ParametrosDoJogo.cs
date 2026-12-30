using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Ps1Engine.Core.Common;

/// <summary>Onde um parâmetro vale: só no jogo inteiro, ou no jogo com a sala podendo trocar.</summary>
public enum OndeVale { Global, SalaOuGlobal }

/// <summary>
/// Um parâmetro do jogo: o id no disco, a chave, o grupo, o nome, a unidade, a faixa e o padrão. O padrão é o número que
/// a engine usa hoje (a constante do C: no PS1 o <c>collision.h</c>, no PS2 o <c>jogador.h</c>), então um jogo sem
/// <c>parametros.json</c> fica igual. No PS1 o valor é inteiro nas unidades da engine (ponto fixo, 1 m = 1024).
/// </summary>
public sealed record ParametroDef(ushort Id, string Chave, string Grupo, string Nome, string Unidade, double Min, double Max, double Padrao, OndeVale Onde);

/// <summary>
/// CP1 (28/11/2026): os parâmetros do jogo. O <c>parametros.json</c> do projeto tem a tabela global e a de cada sala (a
/// sala sobrepõe o global; <c>docs/PARAMETROS_DO_JOGO.md</c> tem a lista de tudo o que se parametriza). O Core confere a
/// faixa, resolve cada sala e compila tudo num bloco só (<c>PARAM.BIN</c>): no PS1 em inteiros de 32 bits (o ponto fixo
/// da engine), no PS2 em float. Mudar um valor refaz só o arquivo do disco (o <c>cd/PARAM.BIN</c> do PS1 no build), sem
/// recompilar a engine.
/// <para>O bloco: "PRM1", u16 versão (1), u16 parâmetros, u16 salas, u16 tipo (0 = int32, 1 = float32); os ids (u16 cada);
/// os valores resolvidos (4 bytes cada, na ordem dos ids), primeiro o global e depois cada sala na ordem dada; no fim,
/// o nome de cada sala em 16 bytes (zeros à direita). Tudo little-endian.</para>
/// </summary>
public sealed class ParametrosDoJogo
{
    public const string Arquivo = "parametros.json";
    public const string ArquivoDisco = "PARAM.BIN";
    public const int TamanhoNomeSala = 16;

    public static readonly IReadOnlyList<ParametroDef> Ps1 =
    [
        new(1, "fisica.gravidade", "física", "Gravidade", "1/1024 m por quadro²", 1, 20, 3, OndeVale.SalaOuGlobal),
        new(2, "fisica.queda_max", "física", "Queda máxima", "1/1024 m por quadro", 40, 400, 160, OndeVale.SalaOuGlobal),
        new(3, "fisica.degrau", "física", "Degrau que se sobe andando", "1/1024 m", 0, 512, 358, OndeVale.SalaOuGlobal),
        new(4, "fisica.subida_degrau", "física", "Subida do degrau por quadro", "1/1024 m", 10, 200, 60, OndeVale.SalaOuGlobal),
        new(5, "jogador.pulo", "jogador", "Velocidade do pulo", "1/1024 m por quadro", 0, 120, 55, OndeVale.SalaOuGlobal),
        new(6, "jogador.raio", "jogador", "Raio da colisão do jogador", "1/1024 m", 128, 512, 256, OndeVale.Global),
        new(7, "fisica.permitir_pulo", "física", "Permitir pular na sala (0 = não, 1 = sim)", "0 ou 1", 0, 1, 1, OndeVale.SalaOuGlobal),
        new(8, "fisica.impedir_queda_borda", "física", "Impedir queda acidental de bordas", "0 ou 1", 0, 1, 0, OndeVale.SalaOuGlobal),
        new(9, "fisica.altura_dano_queda", "física", "Altura mínima para dano de queda (0 = sem dano)", "1/1024 m", 0, 10240, 0, OndeVale.SalaOuGlobal),
    ];

    public static readonly IReadOnlyList<ParametroDef> Ps2 =
    [
        new(1, "fisica.gravidade", "física", "Gravidade", "m/s²", 1, 30, 9.8, OndeVale.SalaOuGlobal),
        new(3, "fisica.degrau", "física", "Degrau que se sobe andando (0 = só pulando)", "m", 0, 0.5, 0, OndeVale.SalaOuGlobal),
        new(5, "jogador.pulo", "jogador", "Velocidade do pulo", "m/s", 0, 10, 4, OndeVale.SalaOuGlobal),
        new(6, "jogador.raio", "jogador", "Raio da colisão do jogador", "m", 0.15, 0.6, 0.3, OndeVale.Global),
        new(7, "jogador.velocidade", "jogador", "Velocidade de andar", "m/s", 0.5, 6, 3, OndeVale.SalaOuGlobal),
        new(8, "jogador.folego", "jogador", "Fôlego da corrida", "s", 0, 120, 15, OndeVale.Global),
    ];

    public bool EhPs2 { get; }
    public IReadOnlyList<ParametroDef> Definicoes => EhPs2 ? Ps2 : Ps1;
    public Dictionary<string, double> Global { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, Dictionary<string, double>> Salas { get; } = new(StringComparer.Ordinal);

    public ParametrosDoJogo(bool ps2) => EhPs2 = ps2;

    public ParametroDef? Def(string chave) => Definicoes.FirstOrDefault(d => d.Chave == chave);

    /// <summary>Os erros: chave desconhecida, fora da faixa, fração no PS1 (inteiro) e o só-global posto numa sala.</summary>
    public List<string> Validar()
    {
        var e = new List<string>();
        void Um(string onde, string chave, double v, bool sala)
        {
            ParametroDef? d = Def(chave);
            if (d == null) e.Add($"{onde}: '{chave}' não é um parâmetro do {(EhPs2 ? "PS2" : "PS1")}");
            else if (v < d.Min || v > d.Max) e.Add($"{onde}: {d.Nome} = {v.ToString(CultureInfo.InvariantCulture)} fora da faixa {d.Min.ToString(CultureInfo.InvariantCulture)} a {d.Max.ToString(CultureInfo.InvariantCulture)} {d.Unidade}");
            else if (!EhPs2 && v != Math.Floor(v)) e.Add($"{onde}: {d.Nome} no PS1 é inteiro ({d.Unidade})");
            else if (sala && d.Onde == OndeVale.Global) e.Add($"{onde}: {d.Nome} vale só para o jogo inteiro");
        }
        foreach (var (k, v) in Global) Um("global", k, v, false);
        foreach (var (s, t) in Salas)
            foreach (var (k, v) in t) Um($"sala '{s}'", k, v, true);
        foreach (string s in Salas.Keys.Where(s => Encoding.ASCII.GetByteCount(s) >= TamanhoNomeSala || s.Any(c => c > 127)))
            e.Add($"sala '{s}': o nome tem de caber em {TamanhoNomeSala - 1} letras sem acento");
        return e;
    }

    /// <summary>O valor que vale na sala (nula = o global): a sala, senão o global, senão o padrão.</summary>
    public double Valor(string chave, string? sala = null)
    {
        ParametroDef d = Def(chave) ?? throw new KeyNotFoundException(chave);
        if (sala != null && Salas.TryGetValue(sala, out var t) && t.TryGetValue(chave, out double vs)) return vs;
        return Global.TryGetValue(chave, out double vg) ? vg : d.Padrao;
    }

    /// <summary>O bloco do disco com o global e as salas pedidas (na ordem da engine: no PS1, a do rooms.json).</summary>
    public byte[] Compilar(IReadOnlyList<string> ordemSalas)
    {
        var erros = Validar();
        if (erros.Count > 0) throw new InvalidDataException("parametros.json recusado: " + string.Join("; ", erros));
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write("PRM1"u8);
        w.Write((ushort)1);
        w.Write((ushort)Definicoes.Count);
        w.Write((ushort)ordemSalas.Count);
        w.Write((ushort)(EhPs2 ? 1 : 0));
        foreach (ParametroDef d in Definicoes) w.Write(d.Id);
        foreach (string? s in new string?[] { null }.Concat(ordemSalas))
            foreach (ParametroDef d in Definicoes)
            {
                double v = Valor(d.Chave, s);
                if (EhPs2) w.Write((float)v);
                else w.Write((int)v);
            }
        foreach (string s in ordemSalas)
        {
            var nome = new byte[TamanhoNomeSala];
            Encoding.ASCII.GetBytes(s, 0, Math.Min(s.Length, TamanhoNomeSala - 1), nome, 0);
            w.Write(nome);
        }
        return ms.ToArray();
    }

    /// <summary>Lê o bloco de volta (a ida e volta do teste e a conferência do disco): o global e cada sala por id.</summary>
    public static (bool Ps2, Dictionary<ushort, double> Global, List<(string Sala, Dictionary<ushort, double> Valores)> Salas) Ler(byte[] bloco)
    {
        using var r = new BinaryReader(new MemoryStream(bloco));
        if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "PRM1") throw new InvalidDataException("não é um PARAM.BIN");
        r.ReadUInt16();
        int n = r.ReadUInt16(), salas = r.ReadUInt16();
        bool ps2 = r.ReadUInt16() == 1;
        ushort[] ids = Enumerable.Range(0, n).Select(_ => r.ReadUInt16()).ToArray();
        Dictionary<ushort, double> Tabela() => ids.ToDictionary(i => i, _ => ps2 ? r.ReadSingle() : (double)r.ReadInt32());
        var g = Tabela();
        var t = Enumerable.Range(0, salas).Select(_ => Tabela()).ToList();
        var nomes = Enumerable.Range(0, salas).Select(_ => Encoding.ASCII.GetString(r.ReadBytes(TamanhoNomeSala)).TrimEnd('\0')).ToList();
        return (ps2, g, nomes.Zip(t).ToList());
    }

    public static ParametrosDoJogo Carregar(string projeto, bool ps2)
    {
        var p = new ParametrosDoJogo(ps2);
        string arq = Path.Combine(projeto, Arquivo);
        if (!File.Exists(arq)) return p;
        JsonNode j = JsonNode.Parse(File.ReadAllText(arq)) ?? new JsonObject();
        foreach (var (k, v) in j["global"]?.AsObject() ?? []) p.Global[k] = v!.GetValue<double>();
        foreach (var (s, t) in j["salas"]?.AsObject() ?? [])
            p.Salas[s] = (t?.AsObject() ?? []).ToDictionary(x => x.Key, x => x.Value!.GetValue<double>(), StringComparer.Ordinal);
        return p;
    }

    public void Gravar(string projeto)
    {
        var erros = Validar();
        if (erros.Count > 0) throw new InvalidDataException("parametros.json recusado: " + string.Join("; ", erros));
        var j = new JsonObject
        {
            ["global"] = new JsonObject(Global.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => KeyValuePair.Create(x.Key, (JsonNode?)x.Value))),
            ["salas"] = new JsonObject(Salas.Where(s => s.Value.Count > 0).OrderBy(s => s.Key, StringComparer.Ordinal).Select(s => KeyValuePair.Create(s.Key,
                (JsonNode?)new JsonObject(s.Value.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => KeyValuePair.Create(x.Key, (JsonNode?)x.Value)))))),
        };
        File.WriteAllText(Path.Combine(projeto, Arquivo), j.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n");
    }

    /// <summary>Aplica as opções de física por sala (<see cref="World.WorldRoomDef"/>) sobre a tabela sem apagar chaves manuais.</summary>
    public void AplicarRegrasDeSalas(World.WorldFile? world)
    {
        if (EhPs2 || world == null) return;
        foreach (World.WorldRoomDef r in world.Rooms)
        {
            string id = r.Id.ToString(CultureInfo.InvariantCulture);
            if (r.PermitirPulo == false || r.ImpedirQuedaBorda || r.AlturaDanoQueda > 0f)
            {
                if (!Salas.TryGetValue(id, out var tbl)) Salas[id] = tbl = new Dictionary<string, double>(StringComparer.Ordinal);
                if (r.PermitirPulo == false && !tbl.ContainsKey("fisica.permitir_pulo")) tbl["fisica.permitir_pulo"] = 0;
                if (r.ImpedirQuedaBorda && !tbl.ContainsKey("fisica.impedir_queda_borda")) tbl["fisica.impedir_queda_borda"] = 1;
                if (r.AlturaDanoQueda > 0f && !tbl.ContainsKey("fisica.altura_dano_queda"))
                    tbl["fisica.altura_dano_queda"] = Math.Clamp(Math.Round(r.AlturaDanoQueda * 1024.0), 0, 10240);
            }
        }
    }
}
