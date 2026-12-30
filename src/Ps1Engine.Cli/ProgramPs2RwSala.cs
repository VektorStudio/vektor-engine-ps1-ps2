using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Cli;

/// <summary>
/// HE16 (22/11/2026), o modo de sala do RenderWare (<see cref="Ps2RwSala"/>):
/// <c>ps1cli ps2 rw-sala &lt;projeto&gt; --de rw_salas/&lt;sala&gt;.json</c> copia os .dff, .bsp e .txd da sala para
/// <c>disco/RW/</c> e refaz o <c>scripts/rw_gerado.lua</c> a partir do json que a tela do Studio grava; mostra o orçamento.
/// </summary>
public static partial class Program
{
    private const string UsoRwSala = "Uso: ps1cli ps2 rw-sala <projeto> --de rw_salas/<sala>.json";

    private static int ExecuteRwSalaPs2(string[] args)
    {
        int i = Array.FindIndex(args, a => a.Equals("--de", StringComparison.OrdinalIgnoreCase));
        string? de = i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        string? proj = args.Where((a, k) => !a.StartsWith("--", StringComparison.Ordinal) && k != i + 1).FirstOrDefault();
        if (de == null || proj == null)
        {
            Console.Error.WriteLine(UsoRwSala);
            return 2;
        }
        try
        {
            string projDir = Path.GetFullPath(proj);
            string json = Path.IsPathRooted(de) ? de : Path.Combine(projDir, de);
            Ps2RwSalaDoc doc = Ps2RwSala.Ler(json);
            Ps2RwSalaResultado r = Ps2RwSala.Salvar(projDir, doc);
            Console.WriteLine($"[PS2 RW-SALA OK] sala \"{doc.Sala}\": {doc.Texturas.Count} .txd, {doc.Modelos.Count} modelo(s), {r.Copiados.Count} arquivo(s) copiado(s) para disco/RW");
            foreach (string l in Ps2RwSala.Texto(r.Orcamento).Split('\n')) Console.WriteLine("  " + l);
            Console.WriteLine($"  o json em {Path.GetRelativePath(projDir, r.Json)}; o Lua em {Path.GetRelativePath(projDir, r.Lua)}");
            return 0;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or InvalidOperationException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            Console.Error.WriteLine("ERRO: " + ex.Message);
            return 1;
        }
    }
}
