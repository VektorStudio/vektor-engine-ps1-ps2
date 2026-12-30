using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using Ps1Engine.Core.Luz;

namespace Ps1Engine.Core.Ps2;

/// <summary>
/// Um objeto posto numa sala do jogo de PS2 (como o ps2.objeto recebe: metros, Y para cima, o giro em radianos).
/// <see cref="Marcas"/>: a versão da sala (DT-200): "" = a sala como ela começa (as marcas desligadas); "1,6" = a versão
/// com as marcas 1 e 6 ligadas (as de um ponto do <c>PERCURSO</c>).
/// </summary>
public sealed record Ps2Colocacao(string Sala, string Modelo, float X, float Y, float Z, float Giro, float Escala, string Marcas = "", bool Colide = true);

/// <summary>
/// MJ6: as lâmpadas da luz assada, a ambiente e as paredes que uma versão de sala põe (as linhas LUZ, AMB e PAR do
/// salas.lua, na ordem do jogo), para a luz assada no PC (<see cref="Ps2LuzAssada.Assar"/>).
/// </summary>
public sealed class Ps2SalaLuz
{
    public List<LampadaPs2> Lampadas { get; } = [];
    public Vector3 Ambiente { get; set; } = new(Ps2LuzAssada.AmbientePadrao);
    public List<(Vector3 Min, Vector3 Max)> Paredes { get; } = [];
}

/// <summary>
/// A oclusão do terreno numa versão de uma sala (DT-200): os fatores (R, G, B; 128 = nada muda) de cada vértice da grade
/// do terreno (<c>lado x lado</c>, linha a linha de -Z para +Z), escurecidos pelos objetos daquela versão; e como o jogo
/// acha a versão: quantos objetos postos acharam a oclusão deles na tabela e a assinatura deles (<see cref="Ps2Oclusao.Assinatura"/>).
/// <see cref="Amostra"/> é o vértice da grade mais escuro e <see cref="Esperado"/> a cor inteira dele (128 = 1,0) que o
/// jogo tem de mostrar (o autoteste OCLUSAOTERRENO).
/// </summary>
public sealed record Ps2OclusaoTerreno(string Sala, string Marcas, int Objetos, uint Assinatura, int Verts, byte[] Fatores, int Amostra, byte[] Esperado)
{
    public int Escurecidos
    {
        get
        {
            int n = 0;
            for (int v = 0; v < Verts; v++) n += Fatores[v * 3] < 128 || Fatores[v * 3 + 1] < 128 || Fatores[v * 3 + 2] < 128 ? 1 : 0;
            return n;
        }
    }
}

/// <summary>A oclusão de um objeto posto: o objeto e os fatores (R, G, B por vértice; 128 = nada muda).</summary>
/// <remarks>MJ6: <see cref="Luz"/> é a cor final com a luz assada do PC (R, G, B por vértice; 128 = 1,0) e
/// <see cref="LuzChave"/> a chave com que o jogo confere que as lâmpadas e as caixas são as mesmas (null/0 = sem).</remarks>
public sealed record Ps2OclusaoObjeto(Ps2Colocacao Onde, int Verts, byte[] Fatores, byte[]? Luz = null, uint LuzChave = 0, Ps2LuzMapa.Mapa? Mapa = null)
{
    public int Escurecidos
    {
        get
        {
            int n = 0;
            for (int v = 0; v < Verts; v++) n += Fatores[v * 3] < 128 || Fatores[v * 3 + 1] < 128 || Fatores[v * 3 + 2] < 128 ? 1 : 0;
            return n;
        }
    }
}

/// <summary>
/// A oclusão de ambiente e o rebote de cor do jogo de PS2 (item 52a), calculados no PC no build (<see cref="OclusaoAmbiente"/>)
/// para cada objeto de cada sala, e gravados numa tabela do <c>src/colisoes_ia.c</c> (o arquivo que vai também no build do
/// disco). Na montagem da sala o mundo.c acha o objeto na tabela (a sala, o modelo e o lugar) e multiplica as cores dos
/// vértices dele uma vez, antes da luz assada: custo zero por quadro.
/// <para>
/// Onde os objetos ficam: o Farol e a maioria dos jogos põem os objetos pelo Lua (o <c>entrar_sala</c>), então o PC roda o
/// <c>scripts/jogo.lua</c> no Lua do PC (<c>tools/ps2_lua/salas.lua</c>) e anota cada <c>ps2.objeto</c> de cada sala, com
/// as marcas desligadas (a sala como ela começa) e de novo com as marcas de cada ponto do <c>PERCURSO</c> (DT-200: as
/// versões da sala por marca, ex.: a ilha do fim com o farol aceso). Um objeto que está em mais de uma versão no mesmo
/// lugar fica com a conta da primeira (a sala como começa). Sem o Lua do PC, só as salas do <c>cena.json</c>. Objeto
/// mudado de lugar depois pelo Lua (<c>ps2.objeto_mover</c>) não acha o lugar na tabela e fica sem a oclusão.
/// </para>
/// <para>
/// O terreno (DT-200): a mesma conta nos vértices da grade dele, com os objetos de cada versão de cada sala tapando a
/// luz, numa tabela do <c>src/terreno_ia.c</c> (<see cref="CTerreno"/>). O terreno é um só para o jogo todo; o mundo.c
/// acha a versão pela sala e pelos objetos postos que acharam a oclusão (a <see cref="Assinatura"/>) e refaz as cores
/// do terreno só quando a versão achada muda (na troca de sala). Sem versão achada, o terreno fica com as cores de sempre.
/// </para>
/// </summary>
public static class Ps2Oclusao
{
    /// <summary>A distância (metros) até onde o lugar do objeto no jogo e o da tabela são o mesmo (o C usa a mesma).</summary>
    public const float Folga = 0.01f;

    /// <summary>O caminho de um arquivo do repositório (procura subindo a partir do projeto e do programa).</summary>
    public static string? NoRepositorio(string projectDir, params string[] partes)
    {
        foreach (string inicio in new[] { projectDir, AppContext.BaseDirectory })
        {
            for (DirectoryInfo? d = new(Path.GetFullPath(inicio)); d != null; d = d.Parent)
            {
                string p = Path.Combine([d.FullName, .. partes]);
                if (File.Exists(p)) return p;
            }
        }
        return null;
    }

    /// <summary>O Lua do PC (o mesmo do jogo, de 32 bits; <c>tools/ps2/lua_pc</c>) ou null.</summary>
    public static string? LuaPc(string projectDir) =>
        Ps2Ferramentas.FindLuaPc(projectDir)
        ?? NoRepositorio(projectDir, "tools", "ps2", "lua_pc", OperatingSystem.IsWindows() ? "lua.exe" : "lua");

    /// <summary>Os nomes das salas que o script cita (nome == "x", sala == "x", sala = "x", ps2.ir_para("x", ...)) e as do cena.json.</summary>
    public static List<string> NomesDasSalas(string lua, IEnumerable<SalaCena> cena)
    {
        var r = new List<string>();
        foreach (Match m in Regex.Matches(lua, "(?:\\b(?:nome|sala)\\s*==\\s*|\\bsala\\s*=\\s*|ir_para\\s*\\(\\s*)\"([^\"\\\\]{1,31})\""))
            if (!r.Contains(m.Groups[1].Value)) r.Add(m.Groups[1].Value);
        foreach (SalaCena s in cena)
            if (s.Nome.Length > 0 && !r.Contains(s.Nome)) r.Add(s.Nome);
        return r;
    }

    /// <summary>Os objetos das salas do cena.json, direto (o mesmo que o cena_sala gerado põe).</summary>
    public static List<Ps2Colocacao> DaCena(IEnumerable<SalaCena> salas) =>
        [.. salas.SelectMany(s => s.Objetos.Select(o => new Ps2Colocacao(s.Nome, o.Modelo, o.X, o.Y, o.Z, o.Giro, o.Escala)))];

    /// <summary>
    /// Roda o script (<paramref name="lua"/>, o texto todo, com o cena_sala no fim) no Lua do PC e devolve os objetos que
    /// cada sala põe. Os erros do script numa sala vão para problemas (o que veio antes do erro fica).
    /// </summary>
    public static List<Ps2Colocacao>? Capturar(string luaPc, string salasLua, string lua, IReadOnlyList<string> salas, List<string> problemas,
                                               Dictionary<(string Sala, string Marcas), Ps2SalaLuz>? luzes = null)
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"ps2salas_{Environment.ProcessId}_{Guid.NewGuid():N}.lua");
        File.WriteAllText(tmp, lua, new UTF8Encoding(false));
        try
        {
            var psi = new ProcessStartInfo(luaPc) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true, StandardOutputEncoding = Encoding.UTF8 };
            psi.ArgumentList.Add(salasLua);
            psi.ArgumentList.Add(tmp);
            foreach (string s in salas) psi.ArgumentList.Add(s);
            using Process p = Process.Start(psi)!;
            Task<string> erroT = p.StandardError.ReadToEndAsync();
            string saida = p.StandardOutput.ReadToEnd();
            if (!p.WaitForExit(60_000))
            {
                p.Kill(true);
                problemas.Add("oclusão do PS2: o Lua do PC passou de 60 s rodando as salas; vai sem a oclusão das salas do Lua.");
                return null;
            }
            if (luzes != null)
                foreach (var (k, v) in LerLuzes(saida)) luzes[k] = v;
            return Ler(saida, problemas);
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            problemas.Add($"oclusão do PS2: o Lua do PC não rodou ({ex.Message}).");
            return null;
        }
        finally
        {
            try { File.Delete(tmp); } catch (IOException) { }
        }
    }

    /// <summary>Lê a saída do salas.lua (as linhas OBJ e ERRO; a 9ª coluna do OBJ, se tiver, são as marcas da versão).</summary>
    public static List<Ps2Colocacao> Ler(string saida, List<string> problemas)
    {
        var r = new List<Ps2Colocacao>();
        foreach (string linha in saida.Split('\n'))
        {
            string[] c = linha.TrimEnd('\r').Split('\t');
            if (c[0] == "ERRO")
            {
                problemas.Add($"oclusão do PS2: o script deu erro rodando no PC ({string.Join(" ", c.Skip(1))}); os objetos da sala depois do erro ficam sem a oclusão.");
                continue;
            }
            if (c[0] == "SEMCOL" && r.Count > 0)
            {
                r[^1] = r[^1] with { Colide = false };
                continue;
            }
            if (c.Length is not (8 or 9) || c[0] != "OBJ") continue;
            float F(int i) => float.Parse(c[i], CultureInfo.InvariantCulture);
            r.Add(new Ps2Colocacao(c[1], c[2], F(3), F(4), F(5), F(6), F(7), c.Length == 9 ? c[8] : ""));
        }
        return r;
    }

    /// <summary>
    /// MJ6: as lâmpadas, a ambiente e as paredes de cada versão de sala (a sala e as marcas) na saída do salas.lua. Cada
    /// SALA zera a versão dela, como a troca de sala do jogo (o LuzAssada_Limpar e o Mundo_ObjetosLimpar).
    /// </summary>
    public static Dictionary<(string Sala, string Marcas), Ps2SalaLuz> LerLuzes(string saida)
    {
        var r = new Dictionary<(string, string), Ps2SalaLuz>();
        foreach (string linha in saida.Split('\n'))
        {
            string[] c = linha.TrimEnd('\r').Split('\t');
            float F(int i) => float.Parse(c[i], CultureInfo.InvariantCulture);
            switch (c[0])
            {
                case "SALA" when c.Length == 3:
                    r[(c[1], c[2])] = new Ps2SalaLuz();
                    break;
                case "LUZ" when c.Length == 11 && r.TryGetValue((c[1], c[10]), out var s):
                    if (s.Lampadas.Count < Ps2LuzAssada.Max && F(8) > 0)
                        s.Lampadas.Add(new LampadaPs2(new Vector3(F(2), F(3), F(4)), new Vector3(F(5), F(6), F(7)), F(8), c[9] == "1"));
                    break;
                case "AMB" when c.Length == 6 && r.TryGetValue((c[1], c[5]), out var s):
                    s.Ambiente = new Vector3(F(2), F(3), F(4));
                    break;
                case "LUZLIMPAR" when c.Length == 3 && r.TryGetValue((c[1], c[2]), out var s):
                    s.Lampadas.Clear();
                    s.Ambiente = new Vector3(Ps2LuzAssada.AmbientePadrao);
                    break;
                case "PAR" when c.Length == 9 && r.TryGetValue((c[1], c[8]), out var s):
                    Vector3 a = new(F(2), F(3), F(4)), b = new(F(5), F(6), F(7));
                    Vector3 mn = Vector3.Min(a, b), mx = Vector3.Max(a, b);
                    // como o Mundo_Parede: sem volume (0,001 m) não entra
                    if (mx.X - mn.X > 0.001f && mx.Y - mn.Y > 0.001f && mx.Z - mn.Z > 0.001f && s.Paredes.Count < Ps2LuzAssada.ParedesMax) s.Paredes.Add((mn, mx));
                    break;
                case "PARLIMPAR" when c.Length == 3 && r.TryGetValue((c[1], c[2]), out var s):
                    s.Paredes.Clear();
                    break;
            }
        }
        return r;
    }

    /// <summary>
    /// A tabela do objeto como o Mundo_OclusaoAchar do mundo.c acha: a 1ª com a mesma sala, o mesmo modelo, os mesmos
    /// vértices e o lugar a até <see cref="Folga"/> (o giro e a escala a até 0,001); -1 se nenhuma.
    /// </summary>
    public static int Achar(IReadOnlyList<Ps2OclusaoObjeto> t, Ps2Colocacao c, int verts)
    {
        for (int i = 0; i < t.Count; i++)
        {
            Ps2Colocacao o = t[i].Onde;
            if (t[i].Verts != verts || MathF.Abs(o.X - c.X) > Folga || MathF.Abs(o.Y - c.Y) > Folga || MathF.Abs(o.Z - c.Z) > Folga ||
                MathF.Abs(o.Giro - c.Giro) > 0.001f || MathF.Abs(o.Escala - c.Escala) > 0.001f)
                continue;
            if (o.Sala == c.Sala && o.Modelo == c.Modelo) return i;
        }
        return -1;
    }

    /// <summary>
    /// A assinatura de uma versão de sala (DT-200), a mesma conta do mundo.c: a soma, em 32 bits, de (índice + 1) x
    /// 2654435761 de cada objeto posto que achou a oclusão na tabela (a ordem não importa).
    /// </summary>
    public static uint Assinatura(IEnumerable<int> achados)
    {
        uint h = 0;
        foreach (int i in achados) h = unchecked(h + (uint)(i + 1) * 2654435761u);
        return h;
    }

    /// <summary>Um ponto do modelo no mundo, com a conta do mundo.c (MontarObjetos): escala, giro em volta de Y e lugar.</summary>
    public static Vector3 NoMundo(Vector3 p, Ps2Colocacao c)
    {
        float cy = MathF.Cos(c.Giro), sy = MathF.Sin(c.Giro);
        float px = p.X * c.Escala, py = p.Y * c.Escala, pz = p.Z * c.Escala;
        return new Vector3(px * cy + pz * sy + c.X, py + c.Y, -px * sy + pz * cy + c.Z);
    }

    /// <summary>
    /// As normais das faces (b − a) × (c − a) de uma malha de triângulos soltos, viradas todas para fora se a soma pesada
    /// apontar para dentro (a mesma regra do Luz_Normais do luz.c).
    /// </summary>
    public static Vector3[] NormaisDasFaces(IReadOnlyList<Vector3> pos)
    {
        int n = pos.Count / 3 * 3;
        var r = new Vector3[pos.Count];
        if (n == 0) return r;
        Vector3 centro = Vector3.Zero;
        for (int i = 0; i < n; i++) centro += pos[i];
        centro /= n;
        float lado = 0f;
        for (int t = 0; t < n; t += 3)
        {
            Vector3 a = pos[t], b = pos[t + 1], c = pos[t + 2];
            Vector3 f = Vector3.Cross(b - a, c - a);
            lado += Vector3.Dot(f, (a + b + c) / 3f - centro);
            float m = f.Length();
            Vector3 u = m < 1e-12f ? Vector3.UnitY : f / m;
            r[t] = r[t + 1] = r[t + 2] = u;
        }
        if (lado < 0f)
            for (int i = 0; i < n; i++) r[i] = -r[i];
        return r;
    }

    /// <summary>A cor média do objeto (0..1): a cor dos vértices vezes a média da textura (a paleta pesada pelo uso).</summary>
    public static Vector3 CorMedia(Ps2Projeto.Ps2ModeloColetado m)
    {
        Vector3 cor = m.Malha.Cor.Count > 0 ? m.Malha.Cor.Aggregate(Vector3.Zero, (s, c) => s + c) / m.Malha.Cor.Count : Vector3.One;
        if (m.Textura is { } t && t.Clut.Length > 0)
        {
            var uso = new long[t.Clut.Length];
            if (t.Bits == 4)
                foreach (byte b in t.Indices) { uso[b & 15]++; uso[b >> 4]++; }
            else
                foreach (byte b in t.Indices) uso[Ps2Projeto.PosicaoClut(b) < t.Clut.Length ? Ps2Projeto.PosicaoClut(b) : 0]++;
            long total = uso.Sum();
            if (total > 0)
            {
                Vector3 tex = Vector3.Zero;
                for (int i = 0; i < t.Clut.Length; i++)
                {
                    uint k = t.Clut[i];
                    tex += uso[i] * new Vector3(k & 0xFF, (k >> 8) & 0xFF, (k >> 16) & 0xFF) / 255f;
                }
                cor *= tex / total;
            }
        }
        return Vector3.Clamp(cor, Vector3.Zero, Vector3.One);
    }

    /// <summary>
    /// A oclusão de cada objeto de uma sala: todos os objetos da sala (e o terreno perto deles, se houver) tapam a luz;
    /// cada vértice usa a normal da face dele. Objeto sem modelo conhecido fica de fora.
    /// </summary>
    public static List<Ps2OclusaoObjeto> Calcular(IReadOnlyList<Ps2Colocacao> sala, IReadOnlyDictionary<string, Ps2Projeto.Ps2ModeloColetado> modelos,
                                                  OclusaoParametros par, Ps2TerrenoDados? terreno = null)
    {
        var tris = new List<TrianguloOclusor>();
        var mundo = new List<(Ps2Colocacao C, Vector3[] P, Vector3[] N)>();
        Vector3 mn = new(float.MaxValue), mx = new(float.MinValue);
        foreach (Ps2Colocacao c in sala)
        {
            if (!modelos.TryGetValue(c.Modelo, out var m) || m.Malha.Pos.Count < 3) continue;
            Vector3[] p = [.. m.Malha.Pos.Select(v => NoMundo(v, c))];
            Vector3[] nl = NormaisDasFaces(m.Malha.Pos);
            float cy = MathF.Cos(c.Giro), sy = MathF.Sin(c.Giro);
            Vector3[] n = [.. nl.Select(v => new Vector3(v.X * cy + v.Z * sy, v.Y, -v.X * sy + v.Z * cy))];
            Vector3 cor = CorMedia(m);
            for (int t = 0; t + 2 < p.Length; t += 3) tris.Add(new TrianguloOclusor(p[t], p[t + 1], p[t + 2], cor));
            foreach (Vector3 v in p)
            {
                mn = Vector3.Min(mn, v);
                mx = Vector3.Max(mx, v);
            }
            mundo.Add((c, p, n));
        }
        if (mundo.Count == 0) return [];
        if (terreno is { } d) tris.AddRange(TerrenoPerto(d, mn - new Vector3(par.Raio), mx + new Vector3(par.Raio)));
        var oc = new OclusaoAmbiente(tris);
        var r = new List<Ps2OclusaoObjeto>(mundo.Count);
        foreach (var (c, p, n) in mundo)
        {
            Vector3[] f = oc.Fatores([.. p.Zip(n)], par);
            byte[] b = new byte[f.Length * 3];
            for (int i = 0; i < f.Length; i++) (b[i * 3], b[i * 3 + 1], b[i * 3 + 2]) = OclusaoAmbiente.Bytes(f[i]);
            r.Add(new Ps2OclusaoObjeto(c, f.Length, b));
        }
        return r;
    }

    /// <summary>Os triângulos que tapam a luz numa versão de sala: os de todos os objetos de modelo conhecido, no mundo.</summary>
    public static List<TrianguloOclusor> TriangulosDosObjetos(IReadOnlyList<Ps2Colocacao> sala, IReadOnlyDictionary<string, Ps2Projeto.Ps2ModeloColetado> modelos,
                                                            out Vector3 mn, out Vector3 mx)
    {
        var tris = new List<TrianguloOclusor>();
        mn = new Vector3(float.MaxValue);
        mx = new Vector3(float.MinValue);
        foreach (Ps2Colocacao c in sala)
        {
            if (!modelos.TryGetValue(c.Modelo, out var m) || m.Malha.Pos.Count < 3) continue;
            Vector3 cor = CorMedia(m);
            Vector3[] p = [.. m.Malha.Pos.Select(v => NoMundo(v, c))];
            for (int t = 0; t + 2 < p.Length; t += 3) tris.Add(new TrianguloOclusor(p[t], p[t + 1], p[t + 2], cor));
            foreach (Vector3 v in p)
            {
                mn = Vector3.Min(mn, v);
                mx = Vector3.Max(mx, v);
            }
        }
        return tris;
    }

    /// <summary>A normal do vértice (i, k) da grade do terreno: a mesma do Ps2Terreno.Ler (as diferenças centrais, Y para cima).</summary>
    public static Vector3 NormalDoTerreno(Ps2TerrenoDados d, int i, int k)
    {
        int lado = d.Lado;
        float celula = d.Tamanho / (lado - 1);
        float A(int x, int z) => d.Altura[Math.Clamp(z, 0, lado - 1) * lado + Math.Clamp(x, 0, lado - 1)];
        return Vector3.Normalize(new Vector3(A(i - 1, k) - A(i + 1, k), 2 * celula, A(i, k - 1) - A(i, k + 1)));
    }

    /// <summary>
    /// A oclusão do terreno numa versão de sala (DT-200): os fatores de cada vértice da grade (lado x lado, R, G, B), com
    /// os objetos da versão tapando a luz (o terreno não tapa a si mesmo: a cor dele já vem com a luz do relevo). Só os
    /// vértices até o raio da caixa dos objetos entram na conta; os outros ficam em 128. Null se nenhum escureceu.
    /// </summary>
    public static byte[]? CalcularTerreno(IReadOnlyList<Ps2Colocacao> sala, IReadOnlyDictionary<string, Ps2Projeto.Ps2ModeloColetado> modelos,
                                          OclusaoParametros par, Ps2TerrenoDados d)
    {
        List<TrianguloOclusor> tris = TriangulosDosObjetos(sala, modelos, out Vector3 mn, out Vector3 mx);
        if (tris.Count == 0 || d.Lado < 2) return null;
        mn -= new Vector3(par.Raio);
        mx += new Vector3(par.Raio);
        var oc = new OclusaoAmbiente(tris);
        Vector3[] dirs = OclusaoAmbiente.Direcoes(par.Raios);
        int lado = d.Lado;
        float passo = d.Tamanho / (lado - 1), ini = -d.Tamanho / 2;
        byte[] f = new byte[lado * lado * 3];
        Array.Fill(f, (byte)128);
        bool algum = false;
        for (int k = 0; k < lado; k++)
            for (int i = 0; i < lado; i++)
            {
                var p = new Vector3(ini + i * passo, d.Altura[k * lado + i], ini + k * passo);
                if (p.X < mn.X || p.X > mx.X || p.Y < mn.Y || p.Y > mx.Y || p.Z < mn.Z || p.Z > mx.Z) continue;
                var (r, g, b) = OclusaoAmbiente.Bytes(oc.Fator(p, NormalDoTerreno(d, i, k), par, dirs));
                int o = (k * lado + i) * 3;
                (f[o], f[o + 1], f[o + 2]) = (r, g, b);
                algum |= r < 128 || g < 128 || b < 128;
            }
        return algum ? f : null;
    }

    /// <summary>
    /// A cor inteira (128 = 1,0) que o jogo mostra num vértice do terreno com o fator: a conta do mundo.c em float, da cor
    /// como o terreno_ia.c grava (4 casas): (u32)(cor x (fator / 128) x 128). (A FPU do EE arredonda para baixo, a do PC
    /// para o mais perto: o autoteste aceita 1 de diferença.)
    /// </summary>
    public static byte CorInteira(float cor, byte fator)
    {
        float c = Ps2Terreno.ComoNoC(cor);
        return (byte)Math.Min(255u, (uint)(c * (fator * (1f / 128f)) * 128f));
    }

    /// <summary>Os triângulos do terreno (a grade do Ps2Terreno, centrada na origem) dentro da caixa.</summary>
    public static IEnumerable<TrianguloOclusor> TerrenoPerto(Ps2TerrenoDados d, Vector3 mn, Vector3 mx)
    {
        int lado = d.Lado;
        float passo = d.Tamanho / (lado - 1), ini = -d.Tamanho / 2;
        Vector3 V(int i, int k) => new(ini + i * passo, d.Altura[k * lado + i], ini + k * passo);
        for (int k = 0; k + 1 < lado; k++)
        {
            float z0 = ini + k * passo;
            if (z0 + passo < mn.Z || z0 > mx.Z) continue;
            for (int i = 0; i + 1 < lado; i++)
            {
                float x0 = ini + i * passo;
                if (x0 + passo < mn.X || x0 > mx.X) continue;
                Vector3 cor = (d.Cor[k * lado + i] + d.Cor[k * lado + i + 1] + d.Cor[(k + 1) * lado + i]) / 3f;
                // os dois triângulos do Terreno_Altura: (a, b, c) e (a, c, d), com a = (i, k), b = (i+1, k), c = (i+1, k+1), d = (i, k+1)
                yield return new TrianguloOclusor(V(i, k), V(i + 1, k), V(i + 1, k + 1), cor);
                yield return new TrianguloOclusor(V(i, k), V(i + 1, k + 1), V(i, k + 1), cor);
            }
        }
    }

    /// <summary>
    /// Os fatores em corridas, como o C lê: pares (quantos neutros, quantos com fator; 0 a 255 cada) seguidos dos R, G, B
    /// dos com fator, até cobrir todos os vértices. Um objeto longe de tudo vira poucos bytes.
    /// </summary>
    public static byte[] Corridas(byte[] fatores, int verts)
    {
        var r = new List<byte>();
        int v = 0;
        bool Neutro(int i) => fatores[i * 3] == 128 && fatores[i * 3 + 1] == 128 && fatores[i * 3 + 2] == 128;
        while (v < verts)
        {
            int n = 0;
            while (v + n < verts && n < 255 && Neutro(v + n)) n++;
            int c = 0;
            while (v + n + c < verts && c < 255 && !Neutro(v + n + c)) c++;
            r.Add((byte)n);
            r.Add((byte)c);
            for (int i = 0; i < c; i++)
            {
                int k = (v + n + i) * 3;
                r.Add(fatores[k]);
                r.Add(fatores[k + 1]);
                r.Add(fatores[k + 2]);
            }
            v += n + c;
        }
        return [.. r];
    }

    /// <summary>De volta das corridas para os fatores (a mesma leitura do C; os testes conferem as duas).</summary>
    public static byte[] DasCorridas(byte[] corridas, int verts)
    {
        byte[] r = new byte[verts * 3];
        Array.Fill(r, (byte)128);
        int v = 0, i = 0;
        while (v < verts && i + 1 < corridas.Length)
        {
            int n = corridas[i], c = corridas[i + 1];
            i += 2;
            v += n;
            for (int k = 0; k < c && v < verts && i + 2 < corridas.Length + 0; k++, v++, i += 3)
            {
                r[v * 3] = corridas[i];
                r[v * 3 + 1] = corridas[i + 1];
                r[v * 3 + 2] = corridas[i + 2];
            }
        }
        return r;
    }

    private static string Num(float v) => v.ToString("0.0###", CultureInfo.InvariantCulture) + "f";

    /// <summary>A tabela em C (g_OclusoesIa, ver o modelos_ia.h) com as corridas de cada objeto.</summary>
    /// <remarks>MJ6: com <paramref name="comLuz"/> (o modelos_ia.h com o luz_chave), cada entrada leva a cor da luz
    /// assada do PC (s_luzN) e a chave, ou 0u, 0.</remarks>
    /// <remarks>F54: com <paramref name="comMapa"/> (o modelos_ia.h com o lm_lado), cada entrada leva o lightmap (s_lmtN: os
    /// texels; s_lmsN: o S/T de cada vértice) e o lado, ou 0, 0, 0.</remarks>
    public static string C(IReadOnlyList<Ps2OclusaoObjeto> objetos, bool comLuz = false, bool comMapa = false)
    {
        comMapa &= comLuz;
        var sb = new StringBuilder();
        sb.Append("\n/* a oclusão de ambiente e o rebote de cor (item 52a, Ps2Oclusao): os fatores de cada objeto posto em cada sala */\n");
        for (int i = 0; i < objetos.Count; i++)
        {
            byte[] c = Corridas(objetos[i].Fatores, objetos[i].Verts);
            sb.Append(CultureInfo.InvariantCulture, $"static const unsigned char s_ao{i}[{c.Length}] = {{");
            sb.Append(string.Join(",", c.Select(b => b.ToString(CultureInfo.InvariantCulture))));
            sb.Append("};\n");
            if (comLuz && objetos[i].Luz is { Length: > 0 } luz)
            {
                sb.Append(CultureInfo.InvariantCulture, $"static const unsigned char s_luz{i}[{luz.Length}] = {{");
                sb.Append(string.Join(",", luz.Select(b => b.ToString(CultureInfo.InvariantCulture))));
                sb.Append("};\n");
            }
            if (comMapa && objetos[i].Mapa is { } mp)
            {
                sb.Append(CultureInfo.InvariantCulture, $"static const unsigned char s_lmt{i}[{mp.Texels.Length}] __attribute__((aligned(16))) = {{");
                sb.Append(string.Join(",", mp.Texels.Select(b => b.ToString(CultureInfo.InvariantCulture))));
                sb.Append("};\n");
                sb.Append(CultureInfo.InvariantCulture, $"static const float s_lms{i}[{mp.St.Length}] = {{");
                sb.Append(string.Join(",", mp.St.Select(f => f.ToString("0.0#####", CultureInfo.InvariantCulture) + "f")));
                sb.Append("};\n");
            }
        }
        string Mapa(int i) => !comMapa ? "" : objetos[i].Mapa is { } mp ? string.Create(CultureInfo.InvariantCulture, $", {mp.Lado}, s_lmt{i}, s_lms{i}") : ", 0, 0, 0";
        string Fim(int i) => (!comLuz ? "" : objetos[i].Luz is { Length: > 0 } ? string.Create(CultureInfo.InvariantCulture, $", {objetos[i].LuzChave}u, s_luz{i}") : ", 0u, 0") + Mapa(i);
        sb.Append(CultureInfo.InvariantCulture, $"const Ps2OclusaoIa g_OclusoesIa[{Math.Max(1, objetos.Count)}] = {{\n");
        if (objetos.Count == 0)
            sb.Append(comMapa ? "    { \"\", \"\", 0, 0, 0, 0, 1, 0, 0, 0, 0u, 0, 0, 0, 0 },\n"
                      : comLuz ? "    { \"\", \"\", 0, 0, 0, 0, 1, 0, 0, 0, 0u, 0 },\n" : "    { \"\", \"\", 0, 0, 0, 0, 1, 0, 0, 0 },\n");
        for (int i = 0; i < objetos.Count; i++)
        {
            Ps2Colocacao o = objetos[i].Onde;
            sb.Append(CultureInfo.InvariantCulture,
                $"    {{ \"{Ps2Projeto.CString(o.Sala)}\", \"{Ps2Projeto.CString(o.Modelo)}\", {Num(o.X)}, {Num(o.Y)}, {Num(o.Z)}, {Num(o.Giro)}, {Num(o.Escala)}, {objetos[i].Verts}, {Corridas(objetos[i].Fatores, objetos[i].Verts).Length}, s_ao{i}{Fim(i)} }},\n");
        }
        sb.Append(CultureInfo.InvariantCulture, $"}};\nconst int g_OclusoesIaCount = {objetos.Count};\n");
        return sb.ToString();
    }

    /// <summary>
    /// A tabela em C do terreno (g_OclusoesTerrIa, ver o terreno_ia.h), com as corridas dos fatores da grade de cada
    /// versão de sala, para o fim do terreno_ia.c.
    /// </summary>
    public static string CTerreno(IReadOnlyList<Ps2OclusaoTerreno> versoes)
    {
        var sb = new StringBuilder();
        sb.Append("\n/* a oclusão de ambiente no terreno (DT-200, Ps2Oclusao): os fatores da grade em cada versão de cada sala */\n");
        for (int i = 0; i < versoes.Count; i++)
        {
            byte[] c = Corridas(versoes[i].Fatores, versoes[i].Verts);
            sb.Append(CultureInfo.InvariantCulture, $"static const unsigned char s_aot{i}[{c.Length}] = {{");
            sb.Append(string.Join(",", c.Select(b => b.ToString(CultureInfo.InvariantCulture))));
            sb.Append("};\n");
        }
        sb.Append(CultureInfo.InvariantCulture, $"const Ps2OclusaoTerrIa g_OclusoesTerrIa[{Math.Max(1, versoes.Count)}] = {{\n");
        if (versoes.Count == 0) sb.Append("    { \"\", 0, 0u, 0, 0, 0, 0, { 0, 0, 0 } },\n");
        for (int i = 0; i < versoes.Count; i++)
        {
            Ps2OclusaoTerreno v = versoes[i];
            sb.Append(CultureInfo.InvariantCulture,
                $"    {{ \"{Ps2Projeto.CString(v.Sala)}\", {v.Objetos}, {v.Assinatura}u, {v.Verts}, {Corridas(v.Fatores, v.Verts).Length}, s_aot{i}, {v.Amostra}, {{ {v.Esperado[0]}, {v.Esperado[1]}, {v.Esperado[2]} }} }}, /* marcas: {(v.Marcas.Length > 0 ? v.Marcas : "nenhuma")} */\n");
        }
        sb.Append(CultureInfo.InvariantCulture, $"}};\nconst int g_OclusoesTerrIaCount = {versoes.Count};\n");
        return sb.ToString();
    }

    /// <summary>
    /// A oclusão do terreno em cada versão de sala (DT-200), com a tabela dos objetos já pronta (para os índices da
    /// assinatura). Versões iguais (os mesmos objetos achados) entram uma vez só.
    /// </summary>
    public static List<Ps2OclusaoTerreno> TerrenoDasVersoes(IEnumerable<IGrouping<(string Sala, string Marcas), Ps2Colocacao>> versoes, IReadOnlyList<Ps2OclusaoObjeto> tabela,
                                                           IReadOnlyDictionary<string, Ps2Projeto.Ps2ModeloColetado> modelos, OclusaoParametros par, Ps2TerrenoDados d)
    {
        var r = new List<Ps2OclusaoTerreno>();
        foreach (var v in versoes)
        {
            List<Ps2Colocacao> lista = [.. v];
            var achados = new List<int>();
            foreach (Ps2Colocacao c in lista)
                if (modelos.TryGetValue(c.Modelo, out var m) && Achar(tabela, c, m.Malha.Pos.Count) is int i and >= 0) achados.Add(i);
            if (achados.Count == 0) continue;
            uint h = Assinatura(achados);
            if (r.Any(x => x.Sala == v.Key.Sala && x.Objetos == achados.Count && x.Assinatura == h)) continue;
            byte[]? f = CalcularTerreno(lista, modelos, par, d);
            if (f == null) continue;
            int verts = d.Lado * d.Lado, amostra = 0, menor = int.MaxValue;
            for (int k = 0; k < verts; k++)
            {
                int s = f[k * 3] + f[k * 3 + 1] + f[k * 3 + 2];
                if (s < menor)
                {
                    menor = s;
                    amostra = k;
                }
            }
            Vector3 cor = d.Cor[amostra];
            byte[] esperado = [CorInteira(cor.X, f[amostra * 3]), CorInteira(cor.Y, f[amostra * 3 + 1]), CorInteira(cor.Z, f[amostra * 3 + 2])];
            r.Add(new Ps2OclusaoTerreno(v.Key.Sala, v.Key.Marcas, achados.Count, h, verts, f, amostra, esperado));
        }
        return r;
    }

    /// <summary>
    /// A oclusão de todas as salas do projeto, para o build (com o <see cref="Ps2ProjetoInfo.Oclusao"/> ligado): os
    /// objetos postos pelo Lua (no Lua do PC, com as versões das marcas do PERCURSO) e pelo cena.json. Devolve o C da
    /// tabela dos objetos (vazia se desligada) e o C da tabela do terreno (<see cref="CTerreno"/>).
    /// </summary>
    public static (string C, int Objetos, int Escurecidos) Gerar(string projectDir, IReadOnlyList<Ps2Projeto.Ps2ModeloColetado> modelos, List<string> problemas)
    {
        var r = GerarTudo(projectDir, modelos, problemas);
        return (r.C, r.Objetos, r.Escurecidos);
    }

    /// <summary>O <see cref="Gerar"/> com o terreno: o C dele e as versões com o terreno escurecido.</summary>
    public static (string C, int Objetos, int Escurecidos, string CTerreno, int Terrenos) GerarTudo(string projectDir, IReadOnlyList<Ps2Projeto.Ps2ModeloColetado> modelos,
                                                                                               List<string> problemas)
    {
        // MJ6: a tabela com a luz assada só vai para a engine que tem os campos dela (o modelos_ia.h do projeto ou da Lite), também a vazia
        string hdr = Ps2Projeto.ResolverHeader(projectDir, "modelos_ia.h") ?? Path.Combine(projectDir, "src", "modelos_ia.h");
        string hdrTexto = File.Exists(hdr) ? File.ReadAllText(hdr) : "";
        bool comLuz = hdrTexto.Contains("luz_chave", StringComparison.Ordinal);
        OclusaoOpcao? op = Ps2Projeto.Info(projectDir)?.Oclusao;
        // F54: o lightmap só com os campos dele no modelos_ia.h; a tabela leva os 3 campos mesmo com a opção desligada
        bool comMapa = comLuz && hdrTexto.Contains("lm_lado", StringComparison.Ordinal), mapaLigado = comMapa && op is { LuzMapa: true };
        if (op is not { Ligada: true }) return (C([], comLuz, comMapa), 0, 0, CTerreno([]), 0);
        OclusaoParametros par = op.Parametros();
        if (par.Validar() is { Count: > 0 } erros)
        {
            problemas.AddRange(erros.Select(e => $"ps2projeto.json: oclusão: {e}; o jogo vai sem a oclusão."));
            return (C([], comLuz, comMapa), 0, 0, CTerreno([]), 0);
        }
        List<SalaCena> cena = Ps2Cena.Ler(projectDir);
        string lua = Encoding.UTF8.GetString(Ps2Projeto.ScriptCompleto(projectDir, [])); // os problemas do script já saem no GerarScript
        var col = new List<Ps2Colocacao>();
        string? luaPc = LuaPc(projectDir), salasLua = NoRepositorio(projectDir, "tools", "ps2_lua", "salas.lua");
        List<Ps2Colocacao>? doLua = null;
        var luzes = new Dictionary<(string Sala, string Marcas), Ps2SalaLuz>();
        if (lua.Trim().Length > 0 && luaPc != null && salasLua != null)
            doLua = Capturar(luaPc, salasLua, lua, NomesDasSalas(lua, cena), problemas, luzes);
        else if (lua.Trim().Length > 0)
            problemas.Add("oclusão do PS2: falta o Lua do PC (sh tools/ps2_setup/lua_pc.sh): só as salas do cena.json ficam com a oclusão.");
        col.AddRange(doLua ?? DaCena(cena));
        if (doLua == null)
            foreach (SalaCena s in cena)
            {
                var lz = new Ps2SalaLuz();
                if (s.Ambiente.Length == 3) lz.Ambiente = new Vector3(s.Ambiente[0], s.Ambiente[1], s.Ambiente[2]);
                lz.Lampadas.AddRange(s.Luzes.Where(l => l.Alcance > 0).Take(Ps2LuzAssada.Max).Select(l => new LampadaPs2(new Vector3(l.X, l.Y, l.Z), new Vector3(l.R, l.G, l.B), l.Alcance, l.Sombra)));
                luzes[(s.Nome, "")] = lz;
            }
        var porNome = new Dictionary<string, Ps2Projeto.Ps2ModeloColetado>(StringComparer.Ordinal);
        foreach (var m in modelos) porNome.TryAdd(m.Nome, m);
        Ps2TerrenoDados? terreno = Ps2Terreno.Ler(projectDir, []);
        var todos = new List<Ps2OclusaoObjeto>();
        // cada versão de cada sala (as marcas desligadas primeiro: o salas.lua escreve nessa ordem)
        var versoes = col.GroupBy(c => (c.Sala, c.Marcas)).ToList();
        foreach (var sala in versoes)
        {
            // o mesmo objeto no mesmo lugar duas vezes (a sala chamada de novo) entra uma vez só
            var unicos = sala.DistinctBy(c => (c.Modelo, MathF.Round(c.X, 3), MathF.Round(c.Y, 3), MathF.Round(c.Z, 3), MathF.Round(c.Giro, 3), MathF.Round(c.Escala, 3))).ToList();
            // numa versão com marcas, só os objetos que a tabela ainda não tem (o jogo acharia a 1ª de qualquer jeito)
            List<Ps2OclusaoObjeto> novos = Calcular(unicos, porNome, par, terreno);
            if (sala.Key.Marcas.Length > 0) novos = [.. novos.Where(o => Achar(todos, o.Onde with { Marcas = "" }, o.Verts) < 0)];
            int inicio = todos.Count;
            todos.AddRange(novos.Select(o => o with { Onde = o.Onde with { Marcas = "" } }));
            // MJ6: a luz assada das lâmpadas desta versão nos objetos que entraram agora (o jogo copia em vez de pintar)
            if (comLuz && luzes.TryGetValue(sala.Key, out Ps2SalaLuz? lz)) Ps2LuzAssada.Assar(todos, inicio, [.. sala], porNome, lz, mapaLigado);
        }
        List<Ps2OclusaoTerreno> terr = terreno != null ? TerrenoDasVersoes(versoes, todos, porNome, par, terreno) : [];
        return (C(todos, comLuz, comMapa), todos.Count, todos.Sum(o => o.Escurecidos), CTerreno(terr), terr.Count);
    }
}
