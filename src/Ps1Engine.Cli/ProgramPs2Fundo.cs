using System.Globalization;
using System.Numerics;
using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Cli;

/// <summary>
/// HE17 (22/11/2026), o fundo pré-renderizado com câmera fixa (docs/ps2/FUNDO_PRE_RENDERIZADO.md, <see cref="Ps2Fundo"/>):
/// <list type="bullet">
/// <item><c>ps1cli ps2 fundo &lt;projeto&gt; --cena &lt;sala.blend|.glb|.gltf&gt; --camera x,y,z --alvo x,y,z --nome F01 [--larga]</c>:
/// o Blender renderiza a cena com a câmera da engine; grava <c>disco/FUNDOS/F01.FND</c> e <c>fundos/F01_256.png</c>;</item>
/// <item><c>ps1cli ps2 fundo &lt;projeto&gt; --de fundos/F01.fundo.json</c>: refaz o .FND, a prévia e o <c>scripts/fundos_gerado.lua</c>
/// a partir da fonte que a tela do Studio grava (<see cref="Ps2FundoCena"/>);</item>
/// <item><c>ps1cli ps2 fundo --conferir</c>: um cubo no Blender contra o rasterizador do Z (o contorno tem de bater).</item>
/// </list>
/// </summary>
public static partial class Program
{
    private const string UsoFundo = "Uso: ps1cli ps2 fundo <projeto> --cena <sala.blend|.glb|.gltf> --camera x,y,z --alvo x,y,z --nome F01 [--larga] | ps1cli ps2 fundo <projeto> --de fundos/F01.fundo.json | ps1cli ps2 fundo --conferir";

    private static int ExecuteFundoPs2(string[] args)
    {
        string? Opt(string n)
        {
            int i = Array.FindIndex(args, a => a.Equals(n, StringComparison.OrdinalIgnoreCase));
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
        static Vector3? Vetor(string? s)
        {
            string[] t = (s ?? "").Split(',');
            if (t.Length != 3) return null;
            var v = new float[3];
            for (int i = 0; i < 3; i++)
                if (!float.TryParse(t[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v[i])) return null;
            return new Vector3(v[0], v[1], v[2]);
        }
        try
        {
            if (args.Contains("--conferir", StringComparer.OrdinalIgnoreCase))
            {
                var relogio = System.Diagnostics.Stopwatch.StartNew();
                List<Ps2FundoConferencia> rs = Ps2Fundo.Conferir(l => Console.WriteLine("  " + l));
                bool ok = true;
                foreach (Ps2FundoConferencia r in rs)
                {
                    // a regra: 99% dos pixels concordam; e a silhueta (interseção / união) passa de 97%, para não aprovar só pelo fundo vazio
                    bool passa = r.Porcentagem >= 99.0 && r.PorcentagemSilhueta >= 97.0;
                    ok &= passa;
                    Console.WriteLine($"  [{(r.TelaLarga ? "16:9" : "4:3")}] concordantes {r.Concordantes}/{r.Pixels} ({r.Porcentagem:0.000}%), silhueta {r.Intersecao}/{r.Uniao} "
                        + $"({r.PorcentagemSilhueta:0.000}%), só na imagem {r.SoImagem}, só no Z {r.SoZ}; caixa da imagem {r.CaixaImagem}, caixa do Z {r.CaixaZ} -> {(passa ? "ok" : "FALHA")}");
                }
                Console.WriteLine(ok ? $"FUNDO CONFERIR OK ({relogio.Elapsed.TotalSeconds:0.0} s)" : "FUNDO CONFERIR FAIL");
                return ok ? 0 : 1;
            }
            if (Opt("--de") is { } de)
            {
                // (HE17, a tela do Studio) refaz o .FND, a prévia e o scripts/fundos_gerado.lua a partir do fundos/NOME.fundo.json
                string? proj = args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal) && a != de);
                if (proj == null)
                {
                    Console.Error.WriteLine(UsoFundo);
                    return 2;
                }
                string projDir = Path.GetFullPath(proj);
                string json = Path.IsPathRooted(de) ? de : Path.Combine(projDir, de);
                Ps2FundoCenaDoc doc = Ps2FundoCena.Ler(json);
                Ps2FundoCenaResultado r = Ps2FundoCena.GerarAsync(projDir, doc, RepoRoot(), new Ps1Engine.Core.Producao.IaExecutorProcesso(), l => Console.WriteLine("  " + l))
                    .GetAwaiter().GetResult();
                Console.WriteLine($"[PS2 FUNDO OK] {Path.GetRelativePath(projDir, r.Fnd)}: {r.Bytes} bytes, cobertura do Z {100 * r.Cobertura:0.0}%, {r.Paredes} caixa(s) de colisão, {r.Tempo.TotalSeconds:0.0} s");
                foreach (string l in r.Relatorio.Split('\n')) Console.WriteLine("  " + l);
                Console.WriteLine($"  a prévia em {Path.GetRelativePath(projDir, r.Previa)}; o Lua em {Path.GetRelativePath(projDir, r.Lua)}");
                return 0;
            }
            var livres = args.Where((a, i) => !a.StartsWith("--", StringComparison.Ordinal) && (i == 0 || !args[i - 1].StartsWith("--", StringComparison.Ordinal) || args[i - 1].Equals("--larga", StringComparison.OrdinalIgnoreCase))).ToList();
            string? cena = Opt("--cena"), nome = Opt("--nome");
            Vector3? pos = Vetor(Opt("--camera")), alvo = Vetor(Opt("--alvo"));
            if (livres.Count == 0 || cena == null || nome == null || pos == null || alvo == null)
            {
                Console.Error.WriteLine(UsoFundo);
                return 2;
            }
            string projeto = Path.GetFullPath(livres[0]);
            bool larga = args.Contains("--larga", StringComparer.OrdinalIgnoreCase);
            Ps2FundoResultado g = Ps2Fundo.Gerar(projeto, Path.GetFullPath(cena), pos.Value, alvo.Value, nome, larga, l => Console.WriteLine("  " + l));
            Console.WriteLine($"[PS2 FUNDO OK] {Path.GetRelativePath(projeto, g.Arquivo)}: {g.Bytes} bytes (o Z em LZ4: {g.ZBytes} bytes), "
                + $"cobertura do Z {100 * g.Cobertura:0.0}%, {g.Triangulos} triângulos, motor {g.Motor}, {g.Tempo.TotalSeconds:0.0} s, tela {(larga ? "16:9" : "4:3")}");
            Console.WriteLine($"  a prévia em {Path.GetRelativePath(projeto, g.Previa)}");
            return 0;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or InvalidOperationException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            Console.Error.WriteLine("ERRO: " + ex.Message);
            return 1;
        }
    }
}
