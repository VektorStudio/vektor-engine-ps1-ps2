namespace Ps1Engine.Core.Build;

/// <summary>
/// E1 (28/11/2026): o projeto novo já nasce com o GDD. O <c>ps1cli new</c> e o <c>ps1cli ps2 novo</c> criam a
/// <c>FILOSOFIA_DO_JOGO.md</c> (o gênero, a filosofia visual, a lore, as câmeras, os controles) e o
/// <c>MAPA_DO_JOGO.md</c> (os atos e as salas, e o perfil do console: os números do hardware e "não medido" em cada
/// orçamento até o primeiro build medir, o E2). No PS2, o <c>scripts/jogo.lua</c> vem com um <c>PERCURSO</c> de um
/// ponto, para a regra 5 valer desde o primeiro gate. Nunca sobrescreve um arquivo que já existe.
/// </summary>
public static class GddInicial
{
    public const string Filosofia = "FILOSOFIA_DO_JOGO.md";
    public const string Mapa = "MAPA_DO_JOGO.md";
    public const string NaoMedido = "não medido";

    /// <summary>O hardware de cada console (o fixo da máquina) e as linhas do orçamento que o E2 preenche.</summary>
    public static IReadOnlyList<(string Recurso, string Hardware)> Hardware(bool ps2) => ps2
        ?
        [
            ("RAM principal (EE)", "32 MB"), ("Memória de vídeo (eDRAM do GS)", "4 MB"), ("RAM de som (SPU2)", "2 MB"),
            ("Vozes de som (SPU2)", "48"), ("RAM do IOP", "2 MB"), ("Quadro (regra 5)", "58 fps ou mais, nenhum acima de 20 ms"),
        ]
        :
        [
            ("RAM principal", "2 MB"), ("Memória de vídeo (VRAM)", "1 MB"), ("RAM de som (SPU)", "512 KB"),
            ("Vozes de som (SPU)", "24"), ("Quadro (regra 16)", "30 fps fixos, média de 26 ou mais"),
        ];

    /// <summary>As linhas do orçamento medido (as que o <c>orcamento</c> do E2 troca pelo número).</summary>
    public static IReadOnlyList<string> Orcamento(bool ps2) => ps2
        ? ["Tamanho do ELF", "Arena livre", "VRAM livre", "SPU2 usada"]
        : ["Tamanho do EXE", "RAM usada", "VRAM livre", "SPU usada"];

    public static string TextoFilosofia(string nome, bool ps2) => $"""
        # A filosofia do jogo: {nome} ({(ps2 ? "PS2" : "PS1")})

        Ler inteiro antes de criar qualquer imagem, história, diálogo ou asset (regra 10). Mudar só com a decisão do usuário.

        ## O gênero

        ## A filosofia visual

        ## A lore

        ## As câmeras

        ## Os controles

        """.Replace("\r\n", "\n", StringComparison.Ordinal);

    public static string TextoMapa(string nome, bool ps2)
    {
        return $"# O mapa do jogo: {nome} ({(ps2 ? "PS2" : "PS1")})\n\n"
            + "Atualizado no mesmo commit de cada mudança que o afeta (regra 8); número sem medida fica \"não medido\".\n\n"
            + "## Os atos\n\n## As salas\n\n"
            + "## O perfil do console\n\n| Recurso | Hardware | Medido |\n|---|---|---|\n"
            + string.Concat(Hardware(ps2).Select(x => $"| {x.Recurso} | {x.Hardware} | {NaoMedido} |\n"))
            + "\n## O orçamento medido (o último build)\n\n| Item | Valor | Fonte |\n|---|---|---|\n"
            + string.Concat(Orcamento(ps2).Select(o => $"| {o} | {NaoMedido} | — |\n"));
    }

    /// <summary>O jogo.lua do projeto de PS2 novo: o iniciar e o quadro vazios e o PERCURSO de um ponto (a regra 5).</summary>
    public const string JogoLuaPs2 = """
        -- O script do jogo (o ps2.* está descrito em src/script.h).

        function iniciar()
        end

        function quadro(n)
        end

        -- a regra 5 do FPS: os pontos que o gate percorre medindo (58 fps ou mais, nenhum quadro acima de 20 ms).
        -- Um ponto por enquanto (onde o jogador nasce); ponha as salas e a grade de cada uma conforme o jogo crescer.
        PERCURSO = {
          { sala = "", x0 = 0, x1 = 0, z0 = 0, z1 = 0, passo = 1, y = 1 },
        }

        """;

    /// <summary>Escreve os arquivos que faltam e devolve os criados (relativos ao projeto).</summary>
    public static List<string> Escrever(string projeto, string nome, bool ps2)
    {
        var criados = new List<string>();
        void Um(string rel, string texto)
        {
            string arq = Path.Combine(projeto, rel);
            if (File.Exists(arq)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(arq)!);
            File.WriteAllText(arq, texto.Replace("\r\n", "\n", StringComparison.Ordinal));
            criados.Add(rel.Replace('\\', '/'));
        }
        Um(Filosofia, TextoFilosofia(nome, ps2));
        Um(Mapa, TextoMapa(nome, ps2));
        if (ps2) Um(Path.Combine("scripts", "jogo.lua"), JogoLuaPs2);
        return criados;
    }
}
