using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2.Modelagem;

namespace Ps1Engine.Core.Ps2;

/// <summary>O que a importação em um passo (MJ7) diz do objeto: o importado, a prévia do PS2, a colisão e o orçamento.</summary>
/// <param name="Caixas">as caixas de colisão de cada cópia (1 = a caixa inteira)</param>
/// <param name="Colisao">de onde as caixas vêm (o colisao.json, a malha ou a caixa inteira, com o motivo)</param>
/// <param name="Orcamento">o que o orçamento do PS2 recusaria no projeto com o objeto (vazio = cabe)</param>
public sealed record Ps2ImportacaoUmPasso(Ps2Importacao Importacao, PreviaPs2 Previa, int Caixas, string Colisao, IReadOnlyList<string> Orcamento)
{
    /// <summary>O relatório para a tela e o terminal, uma linha por assunto.</summary>
    public List<string> Linhas()
    {
        var l = new List<string> { $"{Previa.Nome} (assets/ia/{Previa.Pasta}): {Previa.Resumo()}" };
        if (Previa.Triangulos > Ps2Modelagem.LimiteFaces)
            l.Add($"Passa do limite de {Ps2Modelagem.LimiteFaces} triângulos de um objeto no PS2: a malha fica como veio (reduza na aba 🧱 Modelos 3D se quiser).");
        l.Add($"Colisão: {Colisao}.");
        l.Add(Orcamento.Count == 0 ? "Orçamento do PS2: cabe (RAM, VRAM, SPU e as caixas da sala)." : "Orçamento do PS2: " + string.Join(" ", Orcamento));
        l.AddRange(Importacao.Avisos.Select(a => "! " + a));
        l.AddRange(Previa.Problemas.Select(p => "! " + p));
        return l;
    }
}

/// <summary>
/// MJ7 (27/11/2026): a importação em um passo de um modelo (.glb, .gltf, .fbx, .obj, .ply ou .dff) para o PS2. Junta o que
/// já existia: o <see cref="Ps2Importar.Modelo"/> (a escala pela altura, a textura no atlas), a <see cref="Ps2Previa"/>
/// (a textura em 4 ou 8 bits como o build faz, a VRAM e os LODs que o <c>lod.c</c> monta ao carregar), as caixas de
/// colisão do MJ5 e o orçamento do MJ3. A malha do autor não é reduzida: passar do limite vira aviso. A prévia no
/// PCSX2 é um projeto novo só com o objeto (o jogo novo mostra os objetos na fila de teste na frente do jogador).
/// </summary>
public static class Ps2ImportarUmPasso
{
    public static Ps2ImportacaoUmPasso Importar(string projectDir, string arquivo, string? nome = null, float alturaMetros = 1f)
    {
        Ps2Importacao r = Ps2Importar.Modelo(projectDir, arquivo, nome, alturaMetros);
        PreviaPs2 p = Ps2Previa.De(projectDir, Path.GetFileName(r.Pasta));
        // a colisão como o build decide (o Ps2Projeto.ColetarModelos): o colisao.json, as caixas da malha ou a inteira
        int caixas = 1;
        string colisao;
        if (Ps2Colisao.Ler(r.Pasta) is { } d)
        {
            caixas = Math.Max(1, d.Caixas.Count);
            colisao = $"{caixas} caixa(s) do {Ps2Colisao.Arquivo}";
        }
        else if (Ps2Projeto.MalhaDoObjeto(r.Pasta, r.Objeto) is not { } m)
            colisao = "a caixa inteira (sem malha)";
        else if (Ps2Colisao.DaMalha(m.Pos, out string? motivo) is { } daMalha)
        {
            caixas = daMalha.Count;
            colisao = $"{caixas} caixa(s) tiradas da malha";
        }
        else
            colisao = "a caixa inteira" + (motivo != null ? $" ({motivo})" : " (objeto pequeno ou sem parede em pé)");
        return new Ps2ImportacaoUmPasso(r, p, caixas, colisao, Ps2Orcamento.Recusas(projectDir));
    }

    /// <summary>Um projeto novo em <paramref name="pastaBase"/> só com o objeto, para ver no PCSX2 (compile e rode o projeto devolvido).</summary>
    public static (string Projeto, Ps2ImportacaoUmPasso Relatorio) ProjetoDePrevia(Ps2Ferramentas f, string arquivo, float alturaMetros, string pastaBase)
    {
        Directory.CreateDirectory(pastaBase);
        string nome = "Previa_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", System.Globalization.CultureInfo.InvariantCulture);
        string projeto = Ps2Projeto.Criar(f, pastaBase, nome);
        return (projeto, Importar(projeto, arquivo, null, alturaMetros));
    }
}
