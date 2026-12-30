using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Ps1Engine.Core.Ps2;

/// <summary>A conta de um tipo de NPC (um ator do atores.json), em bytes, pelas tabelas que o <see cref="Ps2Personagem.Codigo"/> grava.</summary>
public sealed record ContaNpc(string Nome, int Vertices, int Ossos, int Clipes, int Quadros, int BytesMalha, int BytesClipes, int BytesTextura, int BytesPorInstancia);

/// <summary>
/// U4 (28/11/2026): o <c>ps1cli ps2 npcs &lt;projeto&gt;</c>. Por tipo de NPC: a memória do modelo (uma vez só, pelo tipo),
/// o que cada instância leva por quadro (a malha pela VIF1 por REF e a paleta de ossos) e, se o percurso já rodou, a linha
/// da multidão medida (<c>PERCURSO_MULTIDAO</c> do <c>build/ps2engine.log</c>).
/// </summary>
public static class Ps2Npcs
{
    /// <summary>Por vértice no C: a posição, a cor (3 float cada), a UV (2 float), 4 ossos e 4 pesos (1 byte cada).</summary>
    public const int BytesVertice = 12 + 12 + 8 + 4 + 4;
    /// <summary>Por osso por quadro do clipe: 3 linhas de 4 float (o g_PersIaMat).</summary>
    public const int BytesMatriz = 48;
    /// <summary>O NPC leve da multidão (o Npc do multidao.c) e quantos cabem (MULT_MAX).</summary>
    public const int BytesNpcLeve = 32, MultidaoMax = 1024;

    public static ContaNpc Conta(string nome, Ps2PersonagemDados d)
    {
        int quadros = d.Clipes.Sum(c => c.Quadros.Count);
        int malha = d.Pos.Count * BytesVertice;
        int clipes = quadros * d.NOssos * BytesMatriz;
        return new ContaNpc(nome, d.Pos.Count, d.NOssos, d.Clipes.Count, quadros, malha, clipes, d.Textura?.BytesVram ?? 0,
                            malha + d.NOssos * BytesMatriz);
    }

    public static List<ContaNpc> Contas(string projectDir, List<string> problemas)
    {
        var r = new List<ContaNpc>();
        foreach (AtorDef a in Ps2Atores.Ler(projectDir))
        {
            string fonte = a.Fonte.StartsWith("preset:", StringComparison.Ordinal) || Path.IsPathRooted(a.Fonte) ? a.Fonte : Path.Combine(projectDir, a.Fonte);
            Ps2PersonagemDados? d = Ps2Personagem.LerAtor(fonte, problemas, a.Altura);
            if (d == null) problemas.Add($"o ator \"{a.Nome}\" ({a.Fonte}) não abriu");
            else r.Add(Conta(a.Nome, d));
        }
        return r;
    }

    /// <summary>A última linha PERCURSO_MULTIDAO do registro do jogo (sem o prefixo), ou null.</summary>
    public static string? Medida(string log) =>
        Regex.Matches(log, @"PERCURSO_MULTIDAO [^\r\n]*").Select(m => m.Value).LastOrDefault();

    public static string Relatorio(string projectDir, int desenhados = 32)
    {
        var problemas = new List<string>();
        List<ContaNpc> contas = Contas(projectDir, problemas);
        var sb = new StringBuilder();
        var ci = CultureInfo.GetCultureInfo("pt-BR");
        static string Kb(int b) => (b / 1024.0).ToString("0.0", CultureInfo.GetCultureInfo("pt-BR")) + " KB";
        if (contas.Count == 0) sb.AppendLine("Nenhum ator no atores.json.");
        foreach (ContaNpc c in contas)
        {
            sb.AppendLine(string.Create(ci, $"{c.Nome}: {c.Vertices / 3} triângulos ({c.Vertices} vértices), {c.Ossos} ossos, {c.Clipes} clipes ({c.Quadros} quadros)"));
            sb.AppendLine(ci, $"  uma vez só na RAM: a malha {Kb(c.BytesMalha)}, os clipes {Kb(c.BytesClipes)}; na VRAM: a textura {Kb(c.BytesTextura)}");
            sb.AppendLine(ci, $"  por instância por quadro (DMA para a VU1): {Kb(c.BytesPorInstancia)}; com {desenhados} desenhados: {Kb(c.BytesPorInstancia * desenhados)} por quadro");
        }
        sb.AppendLine(ci, $"A multidão: {MultidaoMax} NPCs leves de {BytesNpcLeve} bytes = {Kb(MultidaoMax * BytesNpcLeve)} fixos (sem malloc).");
        string log = Path.Combine(projectDir, "build", "ps2engine.log");
        string? m = File.Exists(log) ? Medida(File.ReadAllText(log)) : null;
        sb.AppendLine(m != null ? "Medido no último percurso: " + m : "Sem medida: declare PERCURSO.multidao no jogo.lua e rode o percurso (o gate ou o ps1cli ps2 run).");
        foreach (string p in problemas) sb.AppendLine("Aviso: " + p);
        return sb.ToString();
    }
}
