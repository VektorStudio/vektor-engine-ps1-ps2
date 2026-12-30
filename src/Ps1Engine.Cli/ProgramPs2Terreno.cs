using System.Globalization;
using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Cli;

/// <summary>
/// <c>ps1cli ps2 terreno-gerar [projeto] [--receita arq.json] [--semente S] [--morros F] [--escala M] [--oitavas N]
/// [--aspereza F] [--base F] [--vale F] [--barranco F] [--largura-barranco M] [--inclinacao G] [--estrada "x,z;x,z;..."]
/// [--largura-estrada M] [--abaulado M] [--valeta M] [--largura-valeta M] [--planos "x,z,raio,altura;..."] [--cor | --sem-cor]</c> (GP1,
/// 16/11/2026): o terreno do PS2 por regra (<see cref="Ps2TerrenoGerador"/>). Parte da receita dada, ou da que o projeto
/// já tem (<c>assets/terreno/gerador.json</c>), ou da padrão; as opções mudam só o que dizem. Grava o
/// <c>assets/terreno/altura.png</c> (a anterior fica guardada) e a receita, e mede na grade do jogo.
/// </summary>
public static partial class Program
{
    private static int ExecuteTerrenoGerarPs2(string[] args, string root)
    {
        string? Opt(string n)
        {
            int i = Array.FindIndex(args, a => a.Equals(n, StringComparison.OrdinalIgnoreCase));
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
        float? F(string n) => float.TryParse(Opt(n), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : null;
        int? I(string n) => int.TryParse(Opt(n), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : null;
        var livres = args.Where((a, i) => !a.StartsWith("--", StringComparison.Ordinal) && (i == 0 || !args[i - 1].StartsWith("--", StringComparison.Ordinal))).ToList();
        string projeto = Path.GetFullPath(livres.Count > 0 ? livres[0] : Path.Combine(root, "projects_ps2", "MeuJogoPS2"));
        if (!Directory.Exists(projeto))
        {
            Console.Error.WriteLine($"ERRO: o projeto {projeto} não existe.");
            Console.Error.WriteLine("Uso: ps1cli ps2 terreno-gerar [projeto] [--receita arq.json] [--semente S] [--morros F] [--escala M] [--vale F] [--barranco F] [--largura-barranco M] [--inclinacao G] [--estrada \"x,z;x,z\"] [--largura-estrada M] [--planos \"x,z,raio,altura;...\"] [--praia \"lado,nivel,linha,largura,fundo\"] [--cor | --sem-cor]");
            return 2;
        }
        try
        {
            Ps2TerrenoReceita r = Opt("--receita") is { } arq ? Ps2TerrenoGerador.ReceitaDeJson(File.ReadAllText(arq))
                : Ps2TerrenoGerador.LerReceita(projeto) ?? new Ps2TerrenoReceita();
            r = r with
            {
                Semente = I("--semente") ?? r.Semente,
                Morros = F("--morros") ?? r.Morros,
                EscalaMorros = F("--escala") ?? r.EscalaMorros,
                Oitavas = I("--oitavas") ?? r.Oitavas,
                Aspereza = F("--aspereza") ?? r.Aspereza,
                Base = F("--base") ?? r.Base,
                Vale = F("--vale") ?? r.Vale,
                Barranco = F("--barranco") ?? r.Barranco,
                LarguraBarranco = F("--largura-barranco") ?? r.LarguraBarranco,
                InclinacaoMax = F("--inclinacao") ?? r.InclinacaoMax,
                LarguraEstrada = F("--largura-estrada") ?? r.LarguraEstrada,
                Abaulado = F("--abaulado") ?? r.Abaulado,
                Valeta = F("--valeta") ?? r.Valeta,
                LarguraValeta = F("--largura-valeta") ?? r.LarguraValeta,
                Estrada = Opt("--estrada") is { } e ? Ps2TerrenoTexto.Estrada(e) : r.Estrada,
                Planos = Opt("--planos") is { } p ? Ps2TerrenoTexto.Planos(p) : r.Planos,
                Praia = Opt("--praia") is { } pr ? Ps2TerrenoTexto.Praia(pr) : r.Praia,
                // GP6: --cor grava a cor.png com as cores da receita (ou as padrão); --sem-cor tira as cores da receita
                Cores = args.Contains("--sem-cor") ? null : args.Contains("--cor") ? r.Cores ?? new Ps2TerrenoCores() : r.Cores,
            };
            Ps2TerrenoGerado g = Ps2TerrenoGerador.Gerar(projeto, r);
            Console.WriteLine($"[PS2 TERRENO OK] {Path.GetRelativePath(projeto, g.Arquivo)} (semente {r.Semente}): de {g.Minimo:0.00} a {g.Maximo:0.00} m "
                + $"(desnível {g.Desnivel:0.00} m), inclinação máxima {g.InclinacaoMaxMedida:0.0}° (pedida {g.InclinacaoPedida:0.#}°)");
            if (g.Anterior != null) Console.WriteLine($"  a imagem anterior ficou em {Path.GetRelativePath(projeto, g.Anterior)}");
            if (g.Cor != null) Console.WriteLine($"  a cor em {Path.GetRelativePath(projeto, g.Cor)}" + (g.CorAnterior != null ? $" (a anterior em {Path.GetRelativePath(projeto, g.CorAnterior)})" : ""));
            foreach (string a in g.Avisos) Console.WriteLine("  ⚠ " + a);
            return 0;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or FormatException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("ERRO: " + ex.Message);
            return 1;
        }
    }
}
