using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Ps1Engine.Core.Ps2;

/// <summary>Uma criatura que o script põe numa sala (o ps2.entidade ou o ps2.spawn do Lua). Marca: 0 = a sala como ela
/// começa; n = só aparece com a marca n ligada (ex.: o cão que volta depois do fusível). Ator: o nome do ps2.entidade_ator.</summary>
public sealed record Ps2MapaEntidade(string Sala, string Tipo, float X, float Y, float Z, string Ator, int Marca, bool DoSpawn);

/// <summary>Uma porta do script (o ps2.porta): a caixa (metros, Y para cima), a sala de destino e onde o jogador chega.</summary>
public sealed record Ps2MapaPorta(string Sala, float[] Min, float[] Max, string Destino, float X, float Y, float Z, float Giro);

/// <summary>Uma parede sem desenho do script (o ps2.parede).</summary>
public sealed record Ps2MapaParede(string Sala, float[] A, float[] B);

/// <summary>
/// O mundo que o jogo monta, lido do próprio script (o <c>scripts/jogo.lua</c>) no Lua do PC, sem o emulador: o
/// <c>tools/ps2_lua/salas.lua --mapa</c> roda o iniciar(), o novo_jogo() e o entrar_sala(nome) de cada sala com a API ps2
/// imitada e anota cada objeto, criatura, porta, parede, spawn e o começo do jogador. As abas 👾 Spawns e 🏠 Cena do PS2
/// desenham isso por cima da sala, para ver onde cada coisa nasce. O que o script cria no meio do jogo (no quadro(),
/// por um evento) não passa pelo entrar_sala e não aparece.
/// </summary>
public sealed class Ps2MapaJogo
{
    public List<Ps2Colocacao> Objetos { get; } = [];
    public List<Ps2MapaEntidade> Entidades { get; } = [];
    public List<Ps2MapaPorta> Portas { get; } = [];
    public List<Ps2MapaParede> Paredes { get; } = [];
    /// <summary>A sala e o lugar onde o jogo começa (o ps2.ir_para do iniciar ou do novo_jogo), ou null.</summary>
    public (string Sala, float X, float Y, float Z, float Giro)? Comeco { get; set; }
    /// <summary>Os erros do script rodando no PC (a sala segue com o que veio antes).</summary>
    public List<string> Erros { get; } = [];

    /// <summary>As salas que aparecem no mapa (as do script, na ordem em que aparecem).</summary>
    public List<string> Salas() =>
        [.. Objetos.Select(o => o.Sala).Concat(Entidades.Select(e => e.Sala)).Concat(Portas.Select(p => p.Sala)).Where(s => s.Length > 0).Distinct()];

    /// <summary>Roda o mapa do projeto (null = sem o Lua do PC ou sem o scripts/jogo.lua; o motivo vai em problemas).</summary>
    public static Ps2MapaJogo? Ler(string projectDir, List<string> problemas)
    {
        string script = Path.Combine(projectDir, "scripts", "jogo.lua");
        if (!File.Exists(script))
        {
            problemas.Add("O projeto não tem o scripts/jogo.lua: o mapa mostra só o cena.json e o spawns.json.");
            return null;
        }
        string? lua = Ps2Oclusao.LuaPc(projectDir), salasLua = Ps2Oclusao.NoRepositorio(projectDir, "tools", "ps2_lua", "salas.lua");
        if (lua == null || salasLua == null)
        {
            problemas.Add("Falta o Lua do PC (sh tools/ps2_setup/lua_pc.sh) ou o tools/ps2_lua/salas.lua: o mapa do script fica de fora.");
            return null;
        }
        string texto = File.ReadAllText(script);
        List<string> salas = Ps2Oclusao.NomesDasSalas(texto, Ps2Cena.Ler(projectDir));
        try
        {
            var psi = new ProcessStartInfo(lua) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true, StandardOutputEncoding = Encoding.UTF8 };
            psi.ArgumentList.Add(salasLua);
            psi.ArgumentList.Add(script);
            psi.ArgumentList.Add("--mapa");
            foreach (string s in salas) psi.ArgumentList.Add(s);
            using Process p = Process.Start(psi)!;
            Task<string> erro = p.StandardError.ReadToEndAsync();
            string saida = p.StandardOutput.ReadToEnd();
            if (!p.WaitForExit(30_000))
            {
                p.Kill(true);
                problemas.Add("O Lua do PC passou de 30 s rodando as salas do script: o mapa do script fica de fora.");
                return null;
            }
            Ps2MapaJogo m = DeTexto(saida);
            if (erro.Result.Trim().Length > 0) m.Erros.Add(erro.Result.Trim());
            return m;
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            problemas.Add($"O Lua do PC não rodou ({ex.Message}): o mapa do script fica de fora.");
            return null;
        }
    }

    /// <summary>
    /// Lê a saída do salas.lua --mapa. As linhas de cada marca (a última coluna) entram só quando a mesma coisa não está na
    /// sala como ela começa (o mesmo tipo no mesmo lugar); o ator de cada criatura vem do ATOR com o mesmo id.
    /// </summary>
    public static Ps2MapaJogo DeTexto(string saida)
    {
        var m = new Ps2MapaJogo();
        var atores = new Dictionary<string, string>();
        var linhas = saida.Split('\n').Select(l => l.TrimEnd('\r').Split('\t')).ToList();
        foreach (string[] c in linhas)
            if (c[0] == "ATOR" && c.Length >= 4) atores[c[2]] = c[3];
        static float F(string[] c, int i) => i < c.Length && float.TryParse(c[i], NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : 0f;
        static int Marca(string[] c, int i) => i < c.Length && int.TryParse(c[i], out int v) ? v : 0;
        foreach (string[] c in linhas)
        {
            switch (c[0])
            {
                case "OBJ" when c.Length >= 8:
                    if (c.Length == 8) m.Objetos.Add(new Ps2Colocacao(c[1], c[2], F(c, 3), F(c, 4), F(c, 5), F(c, 6), F(c, 7)));
                    break;
                case "ENT" when c.Length >= 7:
                case "SPAWN" when c.Length >= 6:
                {
                    bool spawn = c[0] == "SPAWN";
                    int marca = Marca(c, spawn ? 6 : 7);
                    string ator = !spawn && atores.TryGetValue(c[6], out string? a) ? a : "";
                    var e = new Ps2MapaEntidade(c[1], c[2], F(c, 3), F(c, 4), F(c, 5), ator, marca, spawn);
                    bool repetida = m.Entidades.Any(x => x.Sala == e.Sala && x.Tipo == e.Tipo && x.DoSpawn == e.DoSpawn &&
                                                         MathF.Abs(x.X - e.X) < 0.01f && MathF.Abs(x.Y - e.Y) < 0.01f && MathF.Abs(x.Z - e.Z) < 0.01f);
                    if (!repetida) m.Entidades.Add(e);
                    break;
                }
                case "PORTA" when c.Length >= 13:
                    if (!m.Portas.Any(x => x.Sala == c[1] && x.Destino == c[8] && MathF.Abs(x.Min[0] - F(c, 2)) < 0.01f && MathF.Abs(x.Min[2] - F(c, 4)) < 0.01f))
                        m.Portas.Add(new Ps2MapaPorta(c[1], [F(c, 2), F(c, 3), F(c, 4)], [F(c, 5), F(c, 6), F(c, 7)], c[8], F(c, 9), F(c, 10), F(c, 11), F(c, 12)));
                    break;
                case "PAREDE" when c.Length >= 8:
                    m.Paredes.Add(new Ps2MapaParede(c[1], [F(c, 2), F(c, 3), F(c, 4)], [F(c, 5), F(c, 6), F(c, 7)]));
                    break;
                case "IR" when c.Length >= 7:
                    if (c[1] == "-" && m.Comeco == null) m.Comeco = (c[2], F(c, 3), F(c, 4), F(c, 5), F(c, 6));
                    break;
                case "ERRO":
                    string erro = string.Join(" ", c.Skip(1));
                    if (!m.Erros.Contains(erro)) m.Erros.Add(erro);
                    break;
            }
        }
        return m;
    }
}
