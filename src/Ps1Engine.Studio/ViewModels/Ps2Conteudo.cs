namespace Ps1Engine.Studio.ViewModels;

/// <summary>
/// O aviso único de "o conteúdo do projeto mudou" entre os painéis da janela do PS2 (07/11, o item A18 do porte): quem
/// grava avisa (a pasta do projeto e o que mudou), e cada painel ouve o que usa. Antes cada painel só relia ao abrir (o
/// modelo importado não aparecia na 🏠 Cena, a sala nova da Cena não aparecia nos 👾 Spawns).
/// </summary>
public static class Ps2Conteudo
{
    /// <summary>Os objetos, os sons, os atores ou o personagem (a aba 📦 Conteúdo, a Produção IA, o compositor...).</summary>
    public const string Modelos = "modelos";
    /// <summary>As salas do cena.json (a 🏠 Cena salvou).</summary>
    public const string Salas = "salas";
    /// <summary>Os spawns do spawns.json.</summary>
    public const string Spawns = "spawns";

    /// <summary>(a pasta do projeto, o que mudou)</summary>
    public static event Action<string, string>? Mudou;

    public static void Avisar(string pasta, string oque) => Mudou?.Invoke(Path.GetFullPath(pasta), oque);

    /// <summary>A mesma pasta (o caminho inteiro, sem diferença de maiúsculas no Windows).</summary>
    public static bool Mesma(string a, string b) =>
        string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
}
