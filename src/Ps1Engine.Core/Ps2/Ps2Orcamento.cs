namespace Ps1Engine.Core.Ps2;

/// <summary>O que um modelo do projeto gasta (os vértices soltos que vão para o jogo e os bytes da textura na VRAM).</summary>
/// <param name="Caixas">as caixas de colisão de cada cópia do modelo na sala (1 = a caixa inteira; MJ5)</param>
public sealed record GastoModelo(string Nome, int Vertices, int BytesVram, int Caixas = 1);

/// <summary>Uma linha do orçamento: o que a sala usa, o limite da engine e o aviso (vazio = folga).</summary>
public sealed record LinhaOrcamento(string Item, int Usado, int Limite, string Unidade, bool Estourou, string Aviso)
{
    public override string ToString() =>
        $"{(Estourou ? "✖" : Aviso.Length > 0 ? "⚠" : "✔")} {Item}: {Usado:N0} de {Limite:N0} {Unidade}{(Aviso.Length > 0 ? " — " + Aviso : "")}";
}

/// <summary>
/// O orçamento de uma sala do jogo de PS2 (item 49e), somado enquanto ela é montada na aba 🏠 Cena, contra os limites
/// reais da engine: os vértices dos objetos posicionados (MODELOS_MAX_VERTS, a montagem do mundo.c), os objetos
/// (MUNDO_COLOCADOS), a RAM deles (~80 bytes por vértice, modelos_ia.h), a VRAM das texturas (do jogo inteiro: todas sobem
/// no começo, <see cref="Ps2Projeto.TexturasBytesMax"/>), as entidades dos spawns (ENT_MAX, com o aviso de custo acima de
/// 20), as lâmpadas e as portas.
/// </summary>
public static class Ps2Orcamento
{
    /// <summary>Os bytes de RAM de cada vértice dos objetos no EE (a posição, a cor, o S/T, a normal, as cores iluminadas: modelos_ia.h).</summary>
    public const int BytesPorVertice = 80;
    /// <summary>A partir de quanto do limite o orçamento avisa.</summary>
    public const double Margem = 0.8;

    private static LinhaOrcamento Linha(string item, int usado, int limite, string unidade, string avisoProprio = "")
    {
        bool estourou = usado > limite;
        string aviso = estourou ? "passa do limite: o que sobrar fica de fora no jogo"
            : avisoProprio.Length > 0 ? avisoProprio
            : usado > limite * Margem ? "perto do limite" : "";
        return new LinhaOrcamento(item, usado, limite, unidade, estourou, aviso);
    }

    /// <summary>
    /// A VRAM que sobra para as texturas depois das 2 telas e do zbuffer de 640x448 (4 MB do GS menos 3 áreas de tela):
    /// ~736 KB na tela de 32 bits e ~2,4 MB na de 16 (DT-113). A fonte e os efeitos também moram aí.
    /// </summary>
    public static int VramLivre(string? tela) => 4 * 1024 * 1024 - 3 * 640 * 448 * (string.Equals(tela?.Trim(), "16", StringComparison.Ordinal) ? 2 : 4);

    public static List<LinhaOrcamento> Sala(SalaCena sala, IReadOnlyList<GastoModelo> modelos, IReadOnlyList<PontoSpawn> spawns, string? tela = "32")
    {
        var porNome = modelos.GroupBy(m => m.Nome).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        int verts = sala.Objetos.Sum(o => porNome.TryGetValue(o.Modelo, out GastoModelo? g) ? g.Vertices : 0);
        int vram = modelos.Sum(m => m.BytesVram);
        int entidades = spawns.Where(s => s.Sala == sala.Nome).Sum(s => Math.Max(0, s.Maximo));
        // MJ5: o jogador guarda até 72 caixas por sala; o que passa some sem aviso no console (as paredes do Lua somam por cima)
        int caixas = sala.Objetos.Where(o => o.Colide).Sum(o => porNome.TryGetValue(o.Modelo, out GastoModelo? g) ? g.Caixas : 1);
        return
        [
            Linha("vértices dos objetos", verts, Ps2Projeto.MaxVertsModelos, "vértices"),
            Linha("objetos na sala", sala.Objetos.Count, Ps2Cena.ObjetosPorSala, "objetos"),
            Linha("RAM dos objetos", verts * BytesPorVertice / 1024, Ps2Projeto.MaxVertsModelos * BytesPorVertice / 1024, "KB"),
            Linha("VRAM das texturas (o jogo inteiro)", vram / 1024, Ps2Projeto.TexturasBytesMax / 1024, "KB"),
            LinhaTela(vram, tela),
            Linha("entidades ao mesmo tempo (spawns)", entidades, Ps2Spawns.EntidadesMax,
                "entidades", entidades > Ps2Spawns.AvisoCusto ? $"acima de {Ps2Spawns.AvisoCusto} pesa no EE e na VU1" : ""),
            Linha("lâmpadas", sala.Luzes.Count, Ps2LuzAssada.Max, "lâmpadas"),
            Linha("portas", sala.Portas.Count, Ps2Cena.PortasPorSala, "portas"),
            Linha("caixas de colisão dos objetos", caixas, Ps2LuzAssada.CaixasMax, "caixas"),
        ];
    }

    /// <summary>As texturas contra a VRAM que sobra na tela escolhida: o que não cabe vai pelo anel (mais lento), não some.</summary>
    private static LinhaOrcamento LinhaTela(int vram, string? tela)
    {
        int livre = VramLivre(tela), bits = string.Equals(tela?.Trim(), "16", StringComparison.Ordinal) ? 16 : 32;
        string aviso = vram > livre
            ? (bits == 32 ? "não cabe tudo de uma vez: o que passar vai pelo anel de texturas (mais lento); a tela de 16 bits deixa ~2,4 MB" : "não cabe tudo de uma vez: o que passar vai pelo anel de texturas (mais lento)")
            : vram > livre * Margem ? "perto do que sobra" : "";
        return new LinhaOrcamento($"sobra da VRAM na tela de {bits} bits", vram / 1024, livre / 1024, "KB", false, aviso);
    }

    /// <summary>
    /// MJ3 (24/11/2026): o que impede a ISO de entrega. Cada sala da cena com uma linha estourada (os vértices, os objetos,
    /// a RAM, a VRAM das texturas, as entidades, as lâmpadas, as portas), cada textura e cada som que a coleta do build
    /// deixaria de fora (a VRAM de <see cref="Ps2Projeto.TexturasBytesMax"/> e a RAM de som de
    /// <see cref="Ps2Projeto.SonsBytesMax"/>). Vazio = cabe tudo.
    /// </summary>
    public static List<string> Recusas(string projectDir)
    {
        var r = new List<string>();
        var problemas = new List<string>();
        List<GastoModelo> modelos = [.. Ps2Projeto.ColetarModelos(projectDir, problemas).Select(c => new GastoModelo(c.Nome, c.Malha.Pos.Count, c.Textura?.BytesVram ?? 0, c.Colisao is { Count: > 0 } cx ? cx.Count : 1))];
        r.AddRange(problemas.Where(p => p.Contains("fica sem textura", StringComparison.Ordinal)).Select(p => "VRAM: " + p));
        problemas.Clear();
        Ps2Projeto.ColetarSons(projectDir, problemas);
        r.AddRange(problemas.Where(p => p.Contains("ficou de fora", StringComparison.Ordinal)).Select(p => "SPU: " + p));
        List<PontoSpawn> spawns = Ps2Spawns.Ler(projectDir);
        string? tela = Ps2Projeto.Info(projectDir)?.Tela;
        foreach (SalaCena s in Ps2Cena.Ler(projectDir))
            r.AddRange(Sala(s, modelos, spawns, tela).Where(l => l.Estourou).Select(l => $"sala {s.Nome}: {l.Item} {l.Usado:N0} de {l.Limite:N0} {l.Unidade}"));
        return r;
    }

    /// <summary>O que cada modelo do projeto gasta (a mesma coleta do build: <see cref="Ps2Projeto.ColetarModelos"/>).</summary>
    public static List<GastoModelo> Modelos(string projectDir)
    {
        var problemas = new List<string>();
        return [.. Ps2Projeto.ColetarModelos(projectDir, problemas).Select(c => new GastoModelo(c.Nome, c.Malha.Pos.Count, c.Textura?.BytesVram ?? 0, c.Colisao is { Count: > 0 } cx ? cx.Count : 1))];
    }
}
