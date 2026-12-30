using Ps1Engine.Core.Build;

namespace Ps1Engine.Cli;

/// <summary>
/// <c>ps1cli atualizar-engine &lt;projeto&gt; [--aplicar]</c> e <c>ps1cli ps2 atualizar-engine [projeto] [--aplicar]</c>
/// (DT-125): sem <c>--aplicar</c> só mostra o que mudaria; com ele copia o código da engine de referência para o
/// projeto, sem tocar no que o build gera nem nos assets, e guarda os arquivos trocados em engine_anterior/.
/// </summary>
public static partial class Program
{
    private static int ExecuteAtualizarEngine(string[] args, bool ps2)
    {
        bool aplicar = args.Any(a => a.Equals("--aplicar", StringComparison.OrdinalIgnoreCase));
        string? arg = args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal));
        string? root = RepoRoot();
        if (arg == null || root == null)
        {
            Console.Error.WriteLine(ps2 ? "Uso: ps1cli ps2 atualizar-engine <projeto> [--aplicar]" : "Uso: ps1cli atualizar-engine <projeto> [--aplicar]");
            return 2;
        }
        string projeto = Path.GetFullPath(arg);
        string? referencia = ps2 ? AtualizarEngine.ReferenciaPs2(projeto, root) : AtualizarEngine.ReferenciaPs1(root, projeto);
        if (referencia == null)
        {
            Console.Error.WriteLine("ERRO: a engine de referência não foi achada no repositório.");
            return 2;
        }
        try
        {
            if (!aplicar)
            {
                PlanoDaEngine plano = AtualizarEngine.Planejar(referencia, projeto, ps2);
                Console.Write(plano.Texto());
                if (!plano.NadaAMudar) Console.WriteLine("Nada foi mudado. Para aplicar: o mesmo comando com --aplicar.");
                return 0;
            }
            AtualizacaoFeita feita = AtualizarEngine.Aplicar(referencia, projeto, ps2);
            Console.Write(feita.Plano.Texto());
            Console.WriteLine(feita.CopiaDeSeguranca != null
                ? $"Feito. Os arquivos trocados estão guardados em {feita.CopiaDeSeguranca}."
                : "Feito (nenhum arquivo foi trocado, só copiados os novos).");
            return 0;
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("ERRO: " + ex.Message);
            return 1;
        }
    }
}
