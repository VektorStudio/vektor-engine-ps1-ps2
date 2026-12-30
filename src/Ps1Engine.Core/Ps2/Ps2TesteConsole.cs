namespace Ps1Engine.Core.Ps2;

/// <summary>O resultado de montar a ISO de teste do console: o projeto, a ISO e os avisos.</summary>
public sealed record Ps2TesteConsoleIso(bool Ok, string Projeto, string? Iso, List<string> Problemas);

/// <summary>
/// A ISO de teste para um PS2 de verdade: um projeto limpo, criado do modelo da engine (engines/ps2/modelo3d), com o
/// que cada parte da engine precisa para se provar no console:
/// <list type="bullet">
/// <item>a intro em MPEG-2 (o IPU) com o som em Vorbis (o .ogg ao lado);</item>
/// <item>a música MIDI (com o FluidR3_GM se ele foi baixado, senão o SoundFont de teste);</item>
/// <item>o personagem com esqueleto e textura (o GLB de teste: PERSIA; ou, com <c>personagensDe</c>, o jogador e os atores .glb de
/// outro projeto, como os personagens que a Produção IA fez para o Farol: PERSIA, ATORTEST e ATORJOGO);</item>
/// <item>um script Lua de teste (LUAJOGO) que escreve na tela.</item>
/// </list>
/// O build é o do disco (os assets no PACOTE.BIN, a intro em VIDEO/). Rodando pelo disco (pelo OPL, sem o ps2link),
/// o jogo não acha o PC: ele mostra o resultado de todos os autotestes na TV (o RESUMO, no quadro 330) e grava o
/// registro inteiro em mc0:/PS2ENGINE/REGISTRO.TXT. O passo a passo está em docs/ps2/TESTE_NO_CONSOLE.md.
/// <para>
/// Só neste jogo de teste (a engine em engines/ps2 não muda): o painel de diagnóstico à direita da tela e as chaves de
/// teste com Select (<c>tools/ps2_teste_console/diagnostico.c</c>), ligados por remendos na cópia do main.c, do mundo.c,
/// do mundo.h e do Makefile do projeto (<see cref="Remendos"/>); a fonte fica menor (8 px) para o painel caber.
/// </para>
/// </summary>
public static class Ps2TesteConsole
{
    public const string Nome = "TesteConsole";

    /// <summary>O script Lua do teste: o título na tela, a contagem dos pulos e um registro a cada 5 s.</summary>
    public const string Script = """
        -- Script de teste do console (Ps2TesteConsole): prova o Lua no PS2 de verdade.
        local pulos, no_ar = 0, false

        function iniciar()
          ps2.log("teste do console: o Lua começou")
          ps2.texto(1, 24, 44, "TESTE DO CONSOLE - VEKTOR ENGINE", 128, 128, 40)
        end

        function quadro(n)
          local _, _, _, chao = ps2.jogador()
          if not chao and not no_ar then pulos = pulos + 1 end
          no_ar = not chao
          ps2.texto(2, 24, 104, string.format("quadro %d  pulos %d  (X pula)", n, pulos), 90, 110, 128)
          if n % 300 == 0 then ps2.log(string.format("teste do console: quadro %d, pulos %d", n, pulos)) end
        end
        """;

    /// <summary>
    /// Com os atores de outro projeto: no começo, cada ator anda de um lado para o outro na frente da câmera (um inimigo
    /// que não vê o jogador e faz a patrulha: o clipe "andar"), para o console mostrar o skin deles.
    /// </summary>
    public const string ScriptAtores = """

        -- os atores (os personagens da Produção IA): andando na frente da câmera
        local function atores_na_tela()
          for i, nome in ipairs(ps2.atores()) do
            local x = -3 + (i - 1) * 2
            local n = ps2.entidade("mob", x, 0, 5 + (i % 2))
            if n then
              ps2.entidade_ator(n, nome)
              ps2.entidade_config(n, { visao = 0, alcance = 0, velocidade = 0.02 })
              ps2.patrulha(n, { x, 4, x, 7 })
            end
          end
          ps2.log(string.format("teste do console: %d ator(es) na tela", #ps2.atores()))
        end
        local iniciar_teste = iniciar
        function iniciar()
          iniciar_teste()
          atores_na_tela()
        end
        """;

    /// <summary>Cria o projeto em <paramref name="pastaProjetos"/> (apaga um teste antigo do mesmo nome: é gerado), monta
    /// o conteúdo, compila o build do disco e grava a ISO. <paramref name="copiarPara"/>: uma cópia da ISO com um nome
    /// claro (TESTE_PS2_ENGINE.iso), ou nulo. <paramref name="personagensDe"/>: um projeto de PS2 de onde vêm o jogador
    /// (o .glb de assets/personagem) e os atores .glb do atores.json (ex.: os do Farol, feitos pela Produção IA), ou nulo
    /// (o personagem de teste).</summary>
    public static Ps2TesteConsoleIso Gerar(Ps2Ferramentas f, string pastaProjetos, string? copiarPara = null, string? personagensDe = null)
    {
        var problemas = new List<string>();
        string projeto = Path.Combine(pastaProjetos, Nome);
        if (Directory.Exists(projeto))
        {
            if (!Ps2Projeto.EhPs2(projeto)) return new Ps2TesteConsoleIso(false, projeto, null, [$"{projeto} existe e não é um projeto de PS2: nada foi apagado."]);
            Directory.Delete(projeto, true); // o teste é sempre gerado de novo, limpo
        }
        Ps2Projeto.Criar(f, pastaProjetos, Nome);
        string teste = Path.Combine(f.Modelos, "modelo3d", "teste");
        void Copiar(string arq, string pasta, string destino)
        {
            string d = Path.Combine(projeto, pasta);
            Directory.CreateDirectory(d);
            File.Copy(Path.Combine(teste, arq), Path.Combine(d, destino), overwrite: true);
        }
        Copiar("video_teste.m2v", "assets/video", "intro.m2v");
        Copiar("som_teste.ogg", "assets/video", "intro.ogg");
        Copiar("musica_teste.mid", Ps2Musica.PastaMusica, "musica.mid");
        if (Ps2Musica.SoundFontPadrao(f.RepoRoot) == null) Copiar("musica_teste.sf2", Ps2Musica.PastaMusica, "instrumentos.sf2");
        Copiar("personagem_teste.glb", Ps2Personagem.PastaPersonagem, "personagem.glb");
        bool comAtores = false;
        if (personagensDe != null)
        {
            if (!Ps2Projeto.EhPs2(personagensDe)) return new Ps2TesteConsoleIso(false, projeto, null, [$"{personagensDe} não é um projeto de PS2."]);
            // o personagens_ia.json do projeto (o jogador e os atores feitos pela Produção IA, mesmo que o jogo ainda use outros),
            // ou o jogador e os atores .glb do próprio jogo
            (string? jogIa, List<AtorDef>? atoresIa) = PersonagensIa(personagensDe);
            string? jog = jogIa ?? Ps2Personagem.Fonte(personagensDe);
            if (jog != null && jog.EndsWith(".glb", StringComparison.OrdinalIgnoreCase) && File.Exists(jog))
                File.Copy(jog, Path.Combine(projeto, Ps2Personagem.PastaPersonagem, "personagem.glb"), overwrite: true);
            else problemas.Add($"{personagensDe}: sem o personagem .glb (fica o de teste).");
            var atores = new List<AtorDef>();
            foreach (AtorDef a in (atoresIa ?? Ps2Atores.Ler(personagensDe)).Where(a => a.Fonte.EndsWith(".glb", StringComparison.OrdinalIgnoreCase)))
            {
                string de = Path.IsPathRooted(a.Fonte) ? a.Fonte : Path.Combine(personagensDe, a.Fonte);
                if (!File.Exists(de)) continue;
                string rel = "assets/atores/" + a.Nome + ".glb";
                Directory.CreateDirectory(Path.Combine(projeto, "assets", "atores"));
                File.Copy(de, Path.Combine(projeto, rel), overwrite: true);
                atores.Add(new AtorDef { Nome = a.Nome, Fonte = rel, Altura = a.Altura });
            }
            Ps2Atores.Salvar(projeto, atores);
            comAtores = atores.Count > 0;
        }
        // o terreno: o morro de teste na frente da câmera (o jogador começa no plano)
        Ps2Terreno.MorroDeTeste(Path.Combine(projeto, "assets", Ps2Terreno.Pasta, Ps2Terreno.ArquivoAltura));
        Ps2ProjetoInfo info = Ps2Projeto.Info(projeto)!;
        info.FonteTamanho = 8; // o tamanho natural da PressStart2P (a falha com 10 era do TEXTOTEST, corrigida em 2026-10-17): o painel de diagnóstico cabe à direita
        info.TerrenoTamanho = 32f;
        info.TerrenoAltura = 4f;
        info.TerrenoLado = 33;
        // 22/11: com os personagens de um jogo, o pacote do quadro é o desse jogo (o "pacoteKb" e o "personagensNaTela" do
        // Farol, DT-143). Sem isso a ISO de teste reservava o pior caso (2 x ~5,2 MB) com os personagens grandes do Farol e o
        // VIDEOTEST ficava sem os 77 KB do quadro do Theora a cada módulo novo de uns 20 KB.
        if (personagensDe != null && Ps2Projeto.Info(personagensDe) is { } origem)
        {
            if (origem.PacoteKb > 0) info.PacoteKb = origem.PacoteKb;
            if (origem.PersonagensNaTela > 0) info.PersonagensNaTela = origem.PersonagensNaTela;
        }
        Ps2Projeto.Salvar(projeto, info);
        Directory.CreateDirectory(Path.Combine(projeto, "scripts"));
        File.WriteAllText(Path.Combine(projeto, "scripts", "jogo.lua"), (Script + (comAtores ? ScriptAtores : "")).Replace("\r\n", "\n", StringComparison.Ordinal) + "\n");
        // o painel de diagnóstico: só neste projeto de teste
        problemas.AddRange(Remendar(f.RepoRoot, projeto));
        if (problemas.Count > 0) return new Ps2TesteConsoleIso(false, projeto, null, problemas);
        Ps2Build b = Ps2Projeto.Compilar(f, projeto, disco: true, fps: true); // a ISO de teste mostra o FPS
        problemas.AddRange(b.Problemas);
        if (!b.Ok)
        {
            problemas.AddRange(b.Log.TakeLast(15));
            return new Ps2TesteConsoleIso(false, projeto, null, problemas);
        }
        Ps2Disco d = Ps2Iso.Gerar(projeto, b.Elf!);
        problemas.AddRange(d.Avisos);
        string iso = d.Iso;
        if (copiarPara != null)
        {
            Directory.CreateDirectory(copiarPara);
            iso = Path.Combine(copiarPara, "TESTE_PS2_ENGINE.iso");
            File.Copy(d.Iso, iso, overwrite: true);
        }
        return new Ps2TesteConsoleIso(true, projeto, iso, problemas);
    }

    public const string ArquivoPersonagensIa = "personagens_ia.json";

    /// <summary>
    /// O <c>personagens_ia.json</c> do projeto: <c>{ "jogador": "assets/.../personagem.glb", "atores": [ { "nome", "fonte" } ] }</c>
    /// (caminhos relativos ao projeto), ou (null, null) se não tem.
    /// </summary>
    public static (string? Jogador, List<AtorDef>? Atores) PersonagensIa(string projeto)
    {
        string arq = Path.Combine(projeto, ArquivoPersonagensIa);
        if (!File.Exists(arq)) return (null, null);
        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(arq));
        var r = doc.RootElement;
        string? jog = r.TryGetProperty("jogador", out var j) && j.GetString() is { Length: > 0 } js ? Path.Combine(projeto, js) : null;
        var atores = new List<AtorDef>();
        if (r.TryGetProperty("atores", out var a) && a.ValueKind == System.Text.Json.JsonValueKind.Array)
            foreach (var x in a.EnumerateArray())
                atores.Add(new AtorDef { Nome = x.GetProperty("nome").GetString() ?? "", Fonte = Path.Combine(projeto, x.GetProperty("fonte").GetString() ?? ""),
                    Altura = x.TryGetProperty("altura", out var al) && al.ValueKind == System.Text.Json.JsonValueKind.Number ? al.GetSingle() : null });
        return (jog, atores);
    }

    /// <summary>
    /// Os remendos do jogo de teste: (arquivo do projeto, o trecho que tem de existir uma vez só, o que entra no lugar).
    /// Se a engine mudar e um trecho sumir, a ISO de teste não é gerada (o problema diz qual).
    /// </summary>
    public static readonly (string Arquivo, string Antes, string Depois)[] Remendos =
    [
        ("Makefile", "build/terreno.o build/terreno_ia.o", "build/terreno.o build/terreno_ia.o build/diagnostico.o"),
        ("src/mundo.h", "#define MUNDO_TEXTOS 11 ", "#define MUNDO_TEXTOS 26 "), // (a linha 7 é a do FPS; o painel do teste usa 8..23)
        ("src/mundo.h", "#define MUNDO_TEXTO_MEDIDOR 9 ", "#define MUNDO_TEXTO_MEDIDOR 24 "), // (MJ10: o medidor depois do painel)
        ("src/mundo.h", "#define MUNDO_TEXTO_MONITOR 10 ", "#define MUNDO_TEXTO_MONITOR 25 "), // (F12, 28/11: o monitor também)
        ("src/main.c", "#include \"terreno.h\"\n", "#include \"terreno.h\"\n#include \"diagnostico.h\"\n"),
        ("src/main.c", "    printf(\"%s\\n\", linha);\n", "    printf(\"%s\\n\", linha);\n    Diag_Linha(linha);\n"),
        ("src/main.c", "    Pacote_UsarEmbutidos();\n", "    Diag_Iniciar(Log);\n    Doutor_Barras(1); /* teste: as barras do doutor ligadas desde o começo */\n    Pacote_UsarEmbutidos();\n"),
        ("src/main.c", "        Mundo_Atualizar(&mundo, mundo.jog_externo ? 0u : botoes);",
         "        botoes = Diag_Quadro(&mundo, botoes, quadro);\n        Mundo_Atualizar(&mundo, mundo.jog_externo ? 0u : botoes);"),
        ("src/mundo.c", "#include \"terreno.h\"\n", "#include \"terreno.h\"\n#include \"diagnostico.h\"\n"),
        ("src/mundo.c", "        skin_vu = Dentro(jogador_screen, cmn, cmx);\n",
         "        skin_vu = Dentro(jogador_screen, cmn, cmx);\n        if (g_DiagSkinEE || g_DiagPersEE) skin_vu = 0; /* teste: Select + Quadrado ou Bola */\n"),
        ("src/mundo.c", "vu_jog = !m->jog_oculto && (skin_vu || Dentro(jogador_screen, m->jmin, m->jmax)); /* a caixa da pose deste quadro */",
         "vu_jog = !m->jog_oculto && (skin_vu || Dentro(jogador_screen, m->jmin, m->jmax)); /* a caixa da pose deste quadro */\n" +
         "    if (g_DiagPersEE) vu_jog = 0; /* teste: Select + Bola */\n    g_DiagVuJog = vu_jog;\n    g_DiagSkinVu = skin_vu;"),
        ("src/mundo.c", "    m->tri_vu1 = 0;\n",
         "    m->tri_vu1 = 0;\n    int diag_tex = s_jped.com_textura;\n    if (g_DiagSemTex) s_jped.com_textura = 0; /* teste: Select + Triângulo */\n"),
        ("src/mundo.c", "    tri_ee += (sem.n + com.n) / 3;", "    s_jped.com_textura = diag_tex;\n    tri_ee += (sem.n + com.n) / 3;"), // (F51, 08/12: a soma por metade da tela)
    ];

    /// <summary>Copia o diagnostico.c/h para o projeto de teste e aplica os <see cref="Remendos"/>; devolve os problemas.</summary>
    public static List<string> Remendar(string repoRoot, string projeto)
    {
        var problemas = new List<string>();
        string origem = Path.Combine(repoRoot, "tools", "ps2_teste_console");
        foreach (string a in new[] { "diagnostico.c", "diagnostico.h" })
        {
            if (!File.Exists(Path.Combine(origem, a))) problemas.Add($"falta tools/ps2_teste_console/{a}");
            else File.Copy(Path.Combine(origem, a), Path.Combine(projeto, "src", a), overwrite: true);
        }
        foreach (var grupo in Remendos.GroupBy(r => r.Arquivo))
        {
            string arq = Path.Combine(projeto, grupo.Key);
            string t = File.ReadAllText(arq).Replace("\r\n", "\n", StringComparison.Ordinal);
            foreach (var (_, antes, depois) in grupo)
            {
                int i = t.IndexOf(antes, StringComparison.Ordinal);
                if (i < 0 || t.IndexOf(antes, i + 1, StringComparison.Ordinal) >= 0)
                {
                    problemas.Add($"o remendo do jogo de teste não acha (uma vez só) em {grupo.Key}: {antes.Split('\n')[0].Trim()}");
                    continue;
                }
                t = t[..i] + depois + t[(i + antes.Length)..];
            }
            File.WriteAllText(arq, t);
        }
        return problemas;
    }
}
