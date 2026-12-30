using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Video;

namespace Ps1Engine.Core.Ps2;

/// <summary>A marca de um projeto de PS2 (<c>ps2projeto.json</c> na pasta do projeto). Projetos de PS1 não têm.</summary>
public sealed class Ps2ProjetoInfo
{
    public const string FileName = "ps2projeto.json";

    /// <summary>
    /// Os campos que esta versão do Studio não conhece, guardados como vieram e gravados de volta (DT-400, 21/10: um Studio
    /// publicado mais velho que o projeto apagou o "pacoteKb", o "skinNaBorda" e a "oclusao" do Farol ao salvar).
    /// </summary>
    [System.Text.Json.Serialization.JsonExtensionData]
    public Dictionary<string, JsonElement>? Desconhecidos { get; set; }

    public string Plataforma { get; set; } = "PS2";
    public string Tipo { get; set; } = "3D";
    public string Nome { get; set; } = "";
    public string Modelo { get; set; } = "modelo3d";

    /// <summary>A fonte do texto do jogo: "pacote:&lt;pasta&gt;/&lt;arquivo&gt;" (as fontes livres de tools/fonts) ou um TTF/OTF do projeto.</summary>
    public string Fonte { get; set; } = "pacote:pressstart2p/PressStart2P-Regular.ttf";

    /// <summary>
    /// Os sons de <c>assets/sons</c> (o nome sem o .vag) com a cópia abafada atrás da parede (DT-181): o SPU2 não tem
    /// filtro por voz, então o build grava também "sons/&lt;nome&gt;~", o som com o passa-baixa de 1 kHz
    /// (<see cref="Audio.GameSounds.Abafar"/>), e o <c>ps2.som3d</c> toca a cópia quando o 1º raio acha parede. null = nenhum.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? SonsAbafados { get; set; }

    /// <summary>Tamanho da fonte em pixels da tela de 640x448 (6 a 40).</summary>
    public int FonteTamanho { get; set; } = 16;

    /// <summary>
    /// Quem desenha o 3D: "vu1" (o padrão: o microprograma próprio da VU1 para o que está inteiro na tela e o recorte do
    /// EE para o resto), "ee" (tudo pelo EE) ou "ps2gl" (a biblioteca ps2gl, LGPL-2.1, estilo OpenGL, que também desenha
    /// pela VU1 com os microprogramas dela). Ver <see cref="Ps2Projeto.Desenhos"/>.
    /// </summary>
    public string Desenho { get; set; } = "vu1";

    /// <summary>
    /// O formato da intro (assets/video/intro.*) no jogo: "mpeg" (o padrão: MPEG-2 decodificado no IPU, até 640x448) ou
    /// "theora" (decodificado no EE, até 320x240). Os dois tocam em todos os desenhos, com o som em Vorbis.
    /// </summary>
    public string Video { get; set; } = "mpeg";

    /// <summary>
    /// As texturas dos objetos no GS: "auto" (o padrão: 4 bits, o PSMT4, quando a imagem já tem até 16 cores, sem perder
    /// nada; senão 8 bits), "4bits" (todas em 16 cores, com o pontilhado ordenado Bayer 4x4 da esteira: metade da VRAM)
    /// ou "8bits" (todas em 256 cores). Ver <see cref="Ps2Projeto.TexturasModos"/>.
    /// </summary>
    public string Texturas { get; set; } = "auto";

    /// <summary>
    /// A paleta das texturas dos objetos (item 36a): "rgb" (o padrão: o corte na mediana e as k-médias em RGB, com o Bayer
    /// em 4 bits) ou "lab" (as k-médias no CIELAB, perto do que o olho vê, e o pontilhado de Floyd–Steinberg).
    /// </summary>
    public string Paleta { get; set; } = "rgb";

    /// <summary>
    /// A tela do jogo: "32" (o padrão: tela e zbuffer de 32 bits) ou "16" (PSMCT16 e PSMZ16 com o pontilhado do GS: as
    /// cores ficam com 5 bits por canal e sobra ~1,7 MB a mais da VRAM para as texturas). Não vale com o desenho "ps2gl".
    /// </summary>
    public string Tela { get; set; } = "32";

    /// <summary>
    /// Quem corta os triângulos que cruzam a borda da tela (item 24): "ee" (o padrão: o recorte do EE) ou "vu1" (o
    /// objeto que cruza a borda vai inteiro para a VU1, que corta lá; alivia o EE quando a câmera fica perto de objetos
    /// grandes). Só no desenho "vu1". A regra do FPS (o percurso do gate) mostra quando vale ligar.
    /// </summary>
    public string Recorte { get; set; } = "ee";

    /// <summary>
    /// O personagem com esqueleto (o jogador e os atores) cuja caixa cruza a borda da tela, na prática com a câmera colada
    /// nele (DT-130): "ee" (o padrão: o EE faz o skin, a luz e o recorte exato; com 4.500 triângulos passa de 30 ms) ou "vu1"
    /// (o skin vai pela VU1 assim mesmo e somem só os triângulos com um vértice fora do volume: atrás da câmera, mais perto
    /// que o plano próximo de 1 m ou fora da faixa do GS). Só no desenho "vu1". O Farol usa "vu1" com os personagens da IA.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? SkinNaBorda { get; set; }

    /// <summary>
    /// O tamanho de cada um dos 2 pacotes do quadro, em KB (DT-143). 0 (o padrão) = o pior caso de todos os limites da
    /// engine (~5,3 MB cada: o heap perde 10,6 MB). O jogo grande mede o dele: o PACOTEPICO do registro (o percurso e o
    /// robô do gate andam por todas as salas) dá o pico, e o pacoteKb fica nele com folga. Um quadro que passar não
    /// estoura: os triângulos que não cabem ficam de fora e o registro avisa (PACOTECHEIO). Mínimo <see cref="PacoteKbMinimo"/>.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int PacoteKb { get; set; }

    /// <summary>O menor pacoteKb aceito: a parte fixa do pacote (o texto, os efeitos, os cabeçalhos: ~450 KB) e folga.</summary>
    public const int PacoteKbMinimo = 1024;

    /// <summary>
    /// DT-489 (29/11): o pacoteKb proposto pelo maior PACOTEPICO do registro de uma rodada (o pico com 25% de folga, em
    /// passos de 256 KB, nunca abaixo do mínimo); null = o registro não tem PACOTEPICO ou o projeto já está nesse tamanho.
    /// </summary>
    public static int? PacoteKbProposto(string registro, int atual)
    {
        int pico = 0;
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(registro, @"PACOTEPICO (\d+) de"))
            pico = Math.Max(pico, int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));
        if (pico == 0) return null;
        int kb = (pico / 64 * 5 / 4 + 255) / 256 * 256;
        kb = Math.Max(kb, PacoteKbMinimo);
        return kb == atual ? null : kb;
    }

    /// <summary>
    /// HE12 (21/11): o tamanho de cada um dos 2 pacotes da cadeia da VIF1 (os lotes da VU1), em KB; o VU1KB do make. 0 (o
    /// padrão) = os 24.000 qwords da engine (375 KB). O jogo com muitos objetos mede o dele pelo VU1PICO do registro; com
    /// a cadeia cheia o registro avisa (VU1CHEIO) e os lotes que não cabem ficam de fora da tela. De
    /// <see cref="PacoteVu1KbMinimo"/> a <see cref="PacoteVu1KbMaximo"/>.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int PacoteVu1Kb { get; set; }

    /// <summary>O menor pacoteVu1Kb aceito: o padrão da engine (24.000 qwords).</summary>
    public const int PacoteVu1KbMinimo = 375;

    /// <summary>O maior pacoteVu1Kb aceito: os 2 pacotes somam 4 MB dos 32 MB da RAM.</summary>
    public const int PacoteVu1KbMaximo = 2048;

    /// <summary>
    /// HE2 (22/11): quantos objetos o jogo aceita (o MODELOS do make); 0 (o padrão) = <see cref="Ps2Projeto.MaxModelos"/>.
    /// Um mapa com cada material cortado em células (o porte do HL2) passa dos 64. A soma dos vértices não muda (o
    /// <see cref="Ps2Projeto.MaxVertsModelos"/>). De <see cref="Ps2Projeto.MaxModelos"/> a <see cref="ModelosMaxMaximo"/>.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int ModelosMax { get; set; }

    /// <summary>O maior modelosMax aceito (as tabelas por objeto da engine somam ~1 KB cada).</summary>
    public const int ModelosMaxMaximo = 512;

    /// <summary>
    /// HE2 etapa 2 (22/11): o modo sala do pacote. Com um valor, o build do disco lê no boot só o diretório do PACOTE.BIN e
    /// cada sala lê do disco os objetos que põe, numa região da RAM deste tamanho em KB (o PACOTE_SALA_KB do make), que
    /// volta ao zero na troca de sala; as texturas deles vão numa região da VRAM de <see cref="VramSalaKb"/>. 0 (o padrão) =
    /// tudo no boot, como antes. De <see cref="PacoteSalaKbMinimo"/> a <see cref="PacoteSalaKbMaximo"/>.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int PacoteSalaKb { get; set; }

    /// <summary>A região da VRAM das texturas dos objetos da sala em KB (0 = <see cref="VramSalaKbPadrao"/>); múltiplo de 32.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int VramSalaKb { get; set; }

    public const int PacoteSalaKbMinimo = 256, PacoteSalaKbMaximo = 12288;
    public const int VramSalaKbPadrao = 512, VramSalaKbMinimo = 64, VramSalaKbMaximo = 2048;

    /// <summary>O erro do modo sala (os números fora dos limites), ou null.</summary>
    public static string? ErroModoSala(int pacoteSalaKb, int vramSalaKb)
    {
        if (pacoteSalaKb == 0 && vramSalaKb == 0) return null;
        if (pacoteSalaKb < PacoteSalaKbMinimo || pacoteSalaKb > PacoteSalaKbMaximo)
            return $"ps2projeto.json: \"pacoteSalaKb\": {pacoteSalaKb} fora de {PacoteSalaKbMinimo} a {PacoteSalaKbMaximo} (0 = os objetos todos no boot).";
        if (vramSalaKb != 0 && (vramSalaKb < VramSalaKbMinimo || vramSalaKb > VramSalaKbMaximo || vramSalaKb % 32 != 0))
            return $"ps2projeto.json: \"vramSalaKb\": {vramSalaKb} fora de {VramSalaKbMinimo} a {VramSalaKbMaximo} ou não é múltiplo de 32 (a página do GS).";
        return null;
    }

    /// <summary>
    /// Quantas cópias de cada tipo de ator aparecem juntas no jogo (DT-143): um jogo de luta com 4 lutadores do mesmo corpo
    /// põe 4. 0 (o padrão) = 1. O pacote do quadro nunca fica abaixo do que o jogador e essas cópias pedem passando inteiros
    /// pelo recorte do EE (o PERSONAGENS do make; a linha PACOTE do registro mostra a conta). De 1 a <see cref="PersonagensNaTelaMax"/>.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int PersonagensNaTela { get; set; }

    /// <summary>O máximo de personagensNaTela: as entidades ao mesmo tempo (o ENT_MAX da engine).</summary>
    public const int PersonagensNaTelaMax = 64;

    /// <summary>
    /// A oclusão de ambiente e o rebote de cor (item 52a): calculados no PC no build para cada objeto de cada sala e
    /// gravados nas cores dos vértices na montagem da sala (custo zero por quadro). Desligada por padrão. Ver
    /// <see cref="Ps2Oclusao"/>.
    /// </summary>
    public Luz.OclusaoOpcao Oclusao { get; set; } = new();

    /// <summary>
    /// Os comandos do jogo para a página de comandos do manual (item 48b): a ação e os botões ("Pegar e falar": "△
    /// Triângulo"). Vêm depois dos da engine (andar, pular, girar a câmera e pausar); o mesmo nome troca o da engine.
    /// </summary>
    public Dictionary<string, string> Comandos { get; set; } = [];

    /// <summary>
    /// O vídeo (8.2b): "480i" (o padrão: entrelaçado com o filtro anti-tremor; o jogador que segurar triângulo + X nos
    /// primeiros 3 segundos passa para 480p, a convenção dos jogos de PS2), "480p" (começa progressivo: só aparece pelo
    /// cabo componente) ou "480i_fixo" (sem a troca). Não vale no desenho "ps2gl" (ele cuida do GS).
    /// </summary>
    public string ModoVideo { get; set; } = "480i";

    /// <summary>A tela larga (8.2c): "auto" (o padrão: a opção 16:9 da BIOS do console), "sim" (16:9) ou "nao" (4:3).</summary>
    public string TelaLarga { get; set; } = "auto";

    /// <summary>O menu antes do jogo (item 25): a tela de título, o Começar/Continuar e as opções (o volume, a vibração, a
    /// tela larga e a posição da imagem). false: o jogo começa direto.</summary>
    public bool Menu { get; set; }

    /// <summary>
    /// A região do vídeo do disco: "NTSC" (o padrão; 60 Hz, os consoles de final 00, 01, 05, 06, 07, 09, 10, 11 e 12) ou
    /// "PAL" (50 Hz, finais 02, 03, 04 e 08). Vai para o VMODE do SYSTEM.CNF (o psdevwiki: BOOT2, VER e VMODE, nessa ordem).
    /// A engine desenha em 640x448 nos dois (o modo PAL de 640x512 está em docs/ps2/PSDEVWIKI_NOTAS.md, para decidir).
    /// </summary>
    public string Regiao { get; set; } = "NTSC";

    /// <summary>A versão do jogo no VER do SYSTEM.CNF ("1.00").</summary>
    public string Versao { get; set; } = "1.00";

    /// <summary>
    /// O ID do jogo no disco (GID3, 20/11/2026): 4 letras, "_", 3 números, ".", 2 números (ABCD_123.45). Vai para o BOOT2
    /// do SYSTEM.CNF, para o nome do ELF de boot e para o nome da ISO na pasta DVD/ do OPL. Escolhido pelo desenvolvedor
    /// (o Studio, o <c>ps1cli ps2 id</c> ou o <c>--id</c> da entrega) ou, vazio, sorteado na primeira ISO e gravado aqui,
    /// para o OPL achar sempre a mesma capa, a mesma configuração e o mesmo cartão virtual (ver <see cref="Ps2Iso.IdDoJogo"/>).
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Id { get; set; }

    /// <summary>
    /// FR5 (21/11/2026, a pesquisa do kit da Sony, item 4): a ordem dos arquivos dentro da ISO, do começo do disco para o
    /// fim (o caminho no disco, com "/"; o "*" vale qualquer trecho, como "VIDEO/*"). O SYSTEM.CNF e o ELF de boot vêm
    /// sempre primeiro; o que a lista não cita vem depois, na ordem de sempre (pasta por pasta, em ordem alfabética). As
    /// pastas e as path tables não mudam: o jogo acha os arquivos pelo diretório. Pesa no disco gravado (o laser anda
    /// menos entre leituras seguidas); pelo OPL no pendrive quase não pesa. Sem a lista, a ISO sai como antes.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? OrdemDisco { get; set; }

    /// <summary>O terreno (assets/terreno/altura.png, ver <see cref="Ps2Terreno"/>): o lado da grade em metros.</summary>
    public float TerrenoTamanho { get; set; } = 64f;

    /// <summary>A altura do terreno onde o mapa é branco, em metros (o preto fica em 0).</summary>
    public float TerrenoAltura { get; set; } = 8f;

    /// <summary>Os vértices da grade do terreno por lado (de 2 a 65: até 64 x 64 células, 8192 triângulos).</summary>
    public int TerrenoLado { get; set; } = 65;

    /// <summary>
    /// O personagem do jogador quando não há um .glb em assets/personagem: o nome de um personagem pronto do Studio
    /// (<see cref="Scene.CharacterPresets.Names"/>) ou vazio (o boneco da engine). Ver <see cref="Ps2Personagem"/>.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public string Personagem { get; set; } = "";

    /// <summary>
    /// O jogo online (item 50): true põe a placa de rede do ps2sdk no ELF (o REDE=sim do Makefile: ~142 KB a mais) e o
    /// "Jogar online" no menu; a rede só liga quando o jogador escolhe. false (o padrão): o jogo sem rede.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Online { get; set; }

    /// <summary>
    /// O HTTPS (RM2, 23/11/2026): true põe o cliente HTTP/HTTPS (o curl e o wolfSSL do ps2dev, TLS 1.2 e 1.3) no jogo
    /// (o HTTPS=sim do Makefile, sempre com o REDE=sim) e libera o ps2.https_pedir no Lua. O wolfSSL é GPLv3: o jogo
    /// distribuído com ele sai sob a GPL. false (o padrão): sem o HTTPS.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Https { get; set; }

    /// <summary>A música do lobby do jogo online (o nome de uma faixa de assets/musica; vazio = a do jogo segue): em laço
    /// enquanto o lobby está aberto, e troca com o fade para a da sala quando a partida começa.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public string MusicaLobby { get; set; } = "";

    /// <summary>Como o item do cartão de cada jogador aparece na sala de espera do online (DT-350): "" (o padrão) = em
    /// texto ao lado do nome; "3d" = o modelo do item (o jogo diz qual, ps2.online_item_modelo) ao lado ou na mão do
    /// personagem; "os_dois" = os dois.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public string ItemSalaEspera { get; set; } = "";

    /// <summary>
    /// A queda segura para 30 fps fixos (item 55, E5; o QUEDA30=sim do Makefile, src/ritmo.h): se 8 dos últimos 60 quadros
    /// passam de 13 ms, o jogo desenha a 30 fps fixos (a lógica segue a 60 Hz) até 3 janelas limpas. false (o padrão): sempre 60.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Queda30 { get; set; }

    /// <summary>
    /// DS11 c (20/11/2026): o modelo da luz no começo do jogo (o LUZ do Makefile, P12): "sh" (o padrão, null) ou "hl" (o
    /// Half-Lambert, mais claro no lado da sombra). O jogo troca durante a partida pelo ps2.luz_modo.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Luz { get; set; }

    /// <summary>
    /// DS11 c: o quadro em paralelo (o SOBREPOR=sim do Makefile, DT-303; só com o desenho pela VU1): o EE monta o quadro
    /// seguinte enquanto o DMA, a VU1 e o GS desenham este. false (o padrão): o laço em série. O ganho só se mede no
    /// console; no Play! do gate o percurso do Farol teve 2 quadros de 33 ms com ele (21/10).
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Sobrepor { get; set; }

    /// <summary>
    /// DS11 c: os pacotes da VU1 escritos pelo UCAB (o UCAB=sim do Makefile, item 20 da fila: o espelho 0x30000000 sem
    /// cache, as escritas juntas de 64 em 64 bytes). Opção de quem mede desempenho (o UCABTEST mostra o tempo). false: o padrão.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Ucab { get; set; }

    /// <summary>
    /// Field Rendering 480i (FIELD=sim no Makefile): offset vertical de 0,5 px por campo + suporte a letterbox GS
    /// via <c>ps2.letterbox(px)</c> para economizar fillrate sem piscar. false: o padrão.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool FieldRender { get; set; }

    /// <summary>
    /// O multitap (item 55, E3; o MULTITAP=sim do Makefile): até 4 controles na porta 1 pelo libmtap, para os jogos de 3 ou 4
    /// lutadores no mesmo console (os módulos XSIO2MAN, XMTAPMAN e XPADMAN da ROM ou os do ps2sdk). false (o padrão): as
    /// portas 1 e 2.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Multitap { get; set; }

    /// <summary>
    /// A abertura em fases (M12 do porte do PS1, 10/11; ver <see cref="Ps2Abertura"/>): antes da intro, até 6 telas com a cor
    /// de fundo, uma imagem de <c>assets/telas</c> no meio e o aparecer, o ficar e o sumir pela curva. null = sem abertura.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public List<Ps2FaseAbertura>? Abertura { get; set; }

    /// <summary>
    /// O modo demonstração (M12 do porte do PS1, 10/11; src/demo.h): com o título parado estes segundos, o jogo toca a fita
    /// <c>disco/DEMO.BIN</c> do projeto (uma fita gravada pelo build FITA=gravar, que começa na tela de título); um botão
    /// ou o fim da fita volta ao título. 0 = desligado; de 5 a 120. Só nos jogos com o menu (<see cref="Menu"/>).
    /// </summary>
    public int Demonstracao { get; set; } = 20;

    /// <summary>true = Start e X não pulam a abertura em fases (o padrão: pulam).</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool AberturaSemPular { get; set; }

    /// <summary>
    /// true = o disco vai sem o vídeo da Vektor Studios no fim da abertura (18/11/2026: o usuário desligou no Ponto
    /// Morto). false (o padrão): o vídeo da marca toca depois da intro do jogo (<see cref="MarcaEngine"/>).
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool SemMarcaEngine { get; set; }

    /// <summary>
    /// Os clipes da mistura de animações do jogador (DT-193, a aba 🧱 Modelos 3D): qual clipe do personagem é o correr e
    /// os lados. null (o padrão) = todos pelo nome do clipe. Ver <see cref="Ps2MisturaClipes"/>.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Ps2MisturaClipes? Mistura { get; set; }
}

/// <summary>
/// Os clipes da mistura de animações do jogador de PS2 (DT-193): o nome do clipe do personagem para o correr, o lado
/// esquerdo e o lado direito. "" = pelo nome do clipe (o jogo procura "correr"/"run", "lado esquerdo"/"left" e "lado
/// direito"/"right"); "-" = nenhum (o andar fica com tudo). Vão para o personagem_ia.c (o g_PersIaMistura), também no
/// build do disco.
/// </summary>
public sealed class Ps2MisturaClipes
{
    /// <summary>"-": sem esse clipe na mistura.</summary>
    public const string Nenhum = "-";

    public string Correr { get; set; } = "";

    public string LadoEsquerdo { get; set; } = "";

    public string LadoDireito { get; set; } = "";

    /// <summary>Os três na ordem do jogo (correr, lado esquerdo, lado direito).</summary>
    public string[] EmOrdem() => [Correr, LadoEsquerdo, LadoDireito];

    /// <summary>true se nenhum foi escolhido (o projeto grava sem o "mistura").</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Vazia => Correr.Length == 0 && LadoEsquerdo.Length == 0 && LadoDireito.Length == 0;
}

/// <summary>O resultado de compilar um projeto de PS2.</summary>
public sealed record Ps2Build(bool Ok, string? Elf, List<string> Log, List<string> Problemas, int ModelosIa, int SonsIa = 0);

/// <summary>O resultado de rodar um projeto de PS2 no Play!.</summary>
public sealed record Ps2Execucao(bool Abriu, List<string> Linhas, string? Problema);

/// <summary>
/// Projeto de jogo de PS2 (a engine de PS2, separada da do PS1): criar a partir de um modelo de <c>engines/ps2/</c>,
/// gerar os modelos da Produção IA para o jogo (<c>src/modelos_ia.c</c>), compilar com o ps2dev (<c>build/jogo.elf</c>)
/// e rodar no Play!, lendo os autotestes de <c>host:ps2engine.log</c>.
/// </summary>
public static class Ps2Projeto
{
    public const string ArquivoLog = "ps2engine.log";

    /// <summary>Limite de vértices dos modelos da IA no jogo (o mesmo MODELOS_MAX_VERTS do modelos_ia.h).</summary>
    public const int MaxVertsModelos = 30000;

    /// <summary>Os desenhos que o modelo3d sabe compilar (a variável DESENHO do Makefile).</summary>
    public static readonly string[] Desenhos = ["vu1", "ee", "ps2gl"];

    /// <summary>Os modos de vídeo do <see cref="Ps2ProjetoInfo.ModoVideo"/> e as telas largas do <see cref="Ps2ProjetoInfo.TelaLarga"/>.</summary>
    public static readonly string[] ModosVideo = ["480i", "480p", "480i_fixo"];
    public static readonly string[] TelasLargas = ["auto", "sim", "nao"];

    /// <summary>Os modos de <see cref="Ps2ProjetoInfo.Texturas"/>.</summary>
    public static readonly string[] TexturasModos = ["auto", "4bits", "8bits"];

    public static bool EhPs2(string projectDir) => File.Exists(Path.Combine(projectDir, Ps2ProjetoInfo.FileName));

    public static Ps2ProjetoInfo? Info(string projectDir)
    {
        string f = Path.Combine(projectDir, Ps2ProjetoInfo.FileName);
        return File.Exists(f) ? JsonSerializer.Deserialize<Ps2ProjetoInfo>(File.ReadAllText(f), Json) : null;
    }

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>Grava o ps2projeto.json (o que o Studio muda na tela do projeto de PS2).</summary>
    public static void Salvar(string projectDir, Ps2ProjetoInfo info) =>
        File.WriteAllText(Path.Combine(projectDir, Ps2ProjetoInfo.FileName), JsonSerializer.Serialize(info, Json) + "\n");

    /// <summary>Localiza um cabeçalho da engine de PS2 no projeto ou, na Lite, na pasta <c>include/</c> do pacote.</summary>
    public static string? ResolverHeader(string projectDir, string nome)
    {
        string local = Path.Combine(projectDir, "src", nome);
        if (File.Exists(local)) return local;
        if (Ps2Ferramentas.ResolverLiteHome() is { } lite)
        {
            string noLite = Path.Combine(lite, "include", nome);
            if (File.Exists(noLite)) return noLite;
        }
        return null;
    }

    public static bool TemHeader(string projectDir, string nome) => ResolverHeader(projectDir, nome) != null;

    /// <summary>Cria <c>projectsDir/nome</c> a partir do modelo (copia o modelo ou o starter Lite e grava a marca de PS2).</summary>
    public static string Criar(Ps2Ferramentas f, string projectsDir, string nome, string modelo = "modelo3d")
    {
        if (string.IsNullOrWhiteSpace(nome) || nome.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw new ArgumentException("Nome de projeto inválido.", nameof(nome));
        string src = Path.Combine(f.Modelos, modelo);
        string? liteStarter = f.LiteHome is { } liteHome
            ? Path.Combine(liteHome, "templates", modelo == "modelo2d" ? "starter_2d" : "starter")
            : null;
        if ((!Directory.Exists(src) || Environment.GetEnvironmentVariable("PS2ENGINE_LITE") == "1") &&
            liteStarter != null && Directory.Exists(liteStarter))
        {
            src = liteStarter;
        }
        if (!Directory.Exists(src)) throw new DirectoryNotFoundException($"Modelo de PS2 '{modelo}' não existe em engines/ps2.");
        string dst = Path.Combine(projectsDir, nome);
        if (Directory.Exists(dst)) throw new IOException($"Já existe a pasta {dst}.");
        foreach (string file in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(src, file);
            if (rel.StartsWith("build", StringComparison.Ordinal)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(dst, rel))!);
            File.Copy(file, Path.Combine(dst, rel));
        }
        string[] pastasAssets = ["sons", "musica", "modelos", "telas", "video", "sprites", "terreno"];
        foreach (string pasta in pastasAssets)
            Directory.CreateDirectory(Path.Combine(dst, "assets", pasta));
        File.WriteAllText(Path.Combine(dst, Ps2ProjetoInfo.FileName), JsonSerializer.Serialize(new Ps2ProjetoInfo { Nome = nome, Modelo = modelo, Tipo = modelo == "modelo2d" ? "2D" : "3D" }, Json));
        Build.GddInicial.Escrever(dst, nome, ps2: true); // E1: a filosofia, o mapa e o PERCURSO de um ponto
        return dst;
    }

    // ------------------------------------------------------------------ modelos da Produção IA -> C

    /// <summary>Objetos no jogo (o MODELOS_MAX do modelos_ia.h).</summary>
    public const int MaxModelos = 64;

    /// <summary>Os objetos que este projeto aceita: o "modelosMax" do ps2projeto.json (HE2) ou <see cref="MaxModelos"/>.</summary>
    public static int MaxModelosDo(string projectDir) =>
        Info(projectDir)?.ModelosMax is int n and >= MaxModelos and <= Ps2ProjetoInfo.ModelosMaxMaximo ? n : MaxModelos;

    /// <summary>
    /// VRAM que as texturas podem usar: os 4 MB do GS menos a tela de 640x448x32, o zbuffer de 32 bits e a sonda do
    /// VRAMTEST (2.310.144 bytes), com uma folga. Cada textura ocupa max(lado, 64) x lado bytes (8 bits por pixel; a
    /// largura do buffer do GS é em múltiplos de 64) mais 1 KB da paleta.
    /// </summary>
    public const int TexturasBytesMax = 1_800_000;

    /// <summary>A malha de um objeto para o PS2: triângulos soltos, Y para cima, a cor e (com textura) o S,T de cada vértice.</summary>
    public sealed record Ps2Malha(List<Vector3> Pos, List<Vector3> Cor, List<Vector2>? St);

    /// <summary>
    /// Uma textura para o GS. 8 bits: um índice por byte (linha a linha) e a paleta de 256 cores já na ordem CSM1. 4 bits
    /// (PSMT4): dois pixels por byte (o da esquerda nos 4 bits de baixo) e 16 cores em ordem.
    /// </summary>
    public sealed record Ps2Textura(int Lado, byte[] Indices, uint[] Clut, int Bits = 8)
    {
        /// <summary>Bytes na VRAM (a textura e a paleta), a mesma conta do graph_vram_size do CarregarUma (mundo.c): o
        /// buffer do PSMT8 em múltiplos de 64 de largura e o do PSMT4 em múltiplos de 128; a paleta de 16 cores ocupa um
        /// bloco de 256 bytes.</summary>
        public int BytesVram => Bits == 4 ? Math.Max(Lado, 128) * Lado / 2 + 256 : Math.Max(Lado, 64) * Lado + 1024;

        /// <summary>O índice da paleta do pixel (x, y), nos dois formatos.</summary>
        public int Indice(int x, int y)
        {
            int i = y * Lado + x;
            return Bits == 4 ? (Indices[i >> 1] >> ((i & 1) * 4)) & 15 : Indices[i];
        }

        /// <summary>
        /// A imagem como o GS mostra (item 49d, a prévia do Studio): cada pixel com a cor da paleta (a de 256 lida na
        /// posição da ordem CSM1, <see cref="PosicaoClut"/>), em ARGB opaco, linha a linha.
        /// </summary>
        public int[] Argb()
        {
            var r = new int[Lado * Lado];
            for (int y = 0; y < Lado; y++)
                for (int x = 0; x < Lado; x++)
                {
                    int k = Indice(x, y);
                    uint c = Clut[Bits == 4 ? k : PosicaoClut(k)];
                    r[y * Lado + x] = unchecked((int)(0xFF000000u | ((c & 0xFF) << 16) | (c & 0xFF00) | ((c >> 16) & 0xFF)));
                }
            return r;
        }
    }

    /// <summary>
    /// A malha de um objeto da Produção IA (o personagem vira uma malha só, na pose parada), Y para cima. Com
    /// <paramref name="comTextura"/>, cada vértice ganha o S,T da mesma projeção em caixa que o PS1 usa nos objetos da
    /// IA (repetição de 1 m; <see cref="Textures.TextureMapping.BoxSt"/>, medida antes de virar o Y), e a cor fica
    /// neutra (1 = a cor da textura).
    /// </summary>
    public static Ps2Malha? MalhaDoObjeto(string pastaObjeto, IaObjeto o, bool comTextura = false)
    {
        if (o.Malha.Length == 0 || !File.Exists(Path.Combine(pastaObjeto, o.Malha))) return null;
        var pos = new List<Vector3>();
        var cor = new List<Vector3>();
        List<Vector2>? st = comTextura ? [] : null;
        void Add(SceneMesh m, Matrix4x4 w)
        {
            foreach (MeshTriangle t in m.Triangles)
            {
                Vector3 a = Vector3.Transform(m.Positions[t.I0], w), b = Vector3.Transform(m.Positions[t.I1], w), c = Vector3.Transform(m.Positions[t.I2], w);
                Vector3 n = Vector3.Cross(b - a, c - a);
                n = n.LengthSquared() > 1e-14f ? Vector3.Normalize(n) : Vector3.UnitY;
                Vector3[] v = [a, b, c];
                Vector2[]? uv = t.Uv is { } u ? [u.A, u.B, u.C] : null;
                CorCanto[]? cc = t.Cores is { } q ? [q.A, q.B, q.C] : null;
                for (int k = 0; k < 3; k++)
                {
                    pos.Add(new Vector3(v[k].X, -v[k].Y, v[k].Z)); // Y para baixo (Studio/PS1) -> Y para cima (este modelo do PS2)
                    // com textura e sem UV própria (a projeção em caixa da esteira, cuja cor do OBJ é a do próprio objeto): a cor
                    // neutra (1 = a cor da textura). HE1: senão, a cor de cada canto (a luz assada por vértice; no GS ela
                    // multiplica a textura); sem ela, a da face (o modelo importado traz a do material)
                    if (st != null && t.Uv == null) cor.Add(Vector3.One);
                    else if (cc != null) cor.Add(new Vector3(cc[k].R / 255f, cc[k].G / 255f, cc[k].B / 255f));
                    else cor.Add(new Vector3(t.R / 255f, t.G / 255f, t.B / 255f));
                    st?.Add(uv?[k] ?? Textures.TextureMapping.BoxSt(v[k], n, 1f));
                }
            }
        }
        if (o.Malha == IaOrquestrador.ArquivoPersonagem)
        {
            if (st != null) return null; // o personagem é pintado pelas cores das peças: não tem textura
            List<SceneObject> objs = SceneFile.Load(Path.Combine(pastaObjeto, o.Malha));
            foreach (var (part, model) in CharacterRig.ModelSpace(objs, objs[0], null, 0)) Add(part.Mesh, Matrix4x4.CreateScale(part.Scale) * model);
        }
        else if (o.Malha == Ps2Importar.ArquivoModelo)
        {
            foreach (SceneObject so in SceneFile.Load(Path.Combine(pastaObjeto, o.Malha))) Add(so.Mesh, so.LocalMatrix);
        }
        else
        {
            Add(IaOrquestrador.LerMalhaDoObjeto(Path.Combine(pastaObjeto, o.Malha), o), Matrix4x4.Identity);
        }
        return new Ps2Malha(pos, cor, st);
    }

    /// <summary>Troca os bits 3 e 4 do índice: a ordem da paleta de 256 cores de 32 bits na VRAM do GS (CSM1).</summary>
    public static int PosicaoClut(int i) => (i & 0xE7) | ((i & 0x08) << 1) | ((i & 0x10) >> 1);

    /// <summary>
    /// A textura do objeto (a <c>textura.png</c> da esteira) em 8 bits: quadrada, lado potência de 2 de 8 a 256 (se não
    /// for, é refeita no lado mais perto pela pixelização da esteira) e até 256 cores (mais que isso, é reduzida). null
    /// se o objeto não tem textura, é personagem ou a imagem não abre.
    /// </summary>
    public static Ps2Textura? TexturaDoObjeto(string pastaObjeto, IaObjeto o, List<string> problemas, string modo = "auto", string modoPaleta = "rgb")
    {
        if (o.Textura.Length == 0 || o.Malha == IaOrquestrador.ArquivoPersonagem) return null;
        string arq = Path.Combine(pastaObjeto, o.Textura);
        if (!File.Exists(arq)) return null;
        byte[] dados = File.ReadAllBytes(arq);
        PixelImage img;
        // HE4 / DT-446: a transparência leva o alfa da imagem para a paleta (a engine lê a paleta e escolhe o recorte ou a mistura)
        string tr = o.Transparencia is "recorte" or "mistura" or "opaca" ? o.Transparencia : "";
        if (tr == "opaca") tr = "";
        try
        {
            using SkiaSharp.SKBitmap? bmp = SkiaSharp.SKBitmap.Decode(dados);
            if (bmp == null) throw new InvalidDataException("não abre");
            if (tr.Length == 0 && o.Transparencia != "opaca")
            {
                int transpCount = 0, semiCount = 0;
                foreach (SkiaSharp.SKColor px in bmp.Pixels)
                {
                    if (px.Alpha < 128) transpCount++;
                    if (px.Alpha is > 16 and < 235) semiCount++;
                }
                if (transpCount > 0 && semiCount <= transpCount / 2)
                    tr = "recorte";
            }
            bool lado2 = bmp.Width == bmp.Height && bmp.Width is >= 8 and <= 256 && (bmp.Width & (bmp.Width - 1)) == 0;
            var cores = new HashSet<uint>();
            if (lado2)
            {
                foreach (SkiaSharp.SKColor c in bmp.Pixels)
                    cores.Add((uint)c.Red | ((uint)c.Green << 8) | ((uint)c.Blue << 16) | (tr.Length > 0 ? (uint)c.Alpha << 24 : 0u));
            }
            if (lado2 && (modo == "4bits" ? cores.Count <= 16 : cores.Count <= 256))
            {
                var px = bmp.Pixels.Select(c => new RgbaColor(c.Red, c.Green, c.Blue, tr.Length > 0 ? c.Alpha : (byte)255)).ToArray();
                img = new PixelImage(bmp.Width, bmp.Height, px, cores.Count);
            }
            else if (tr == "recorte")
            {
                // DT-446: qualquer PNG (grande, não quadrado ou >256 cores) mantém o recorte por alfa:
                // índice 0 = transparente (alfa 0x00 no GS), demais cores opacas quantizadas em até 15 (4bpp) ou 255 (8bpp)
                int lado = 8;
                while (lado < 256 && lado * 2 <= Math.Max(bmp.Width, bmp.Height)) lado *= 2;
                if (lado2) lado = bmp.Width;
                return QuantizarComRecorte(bmp, lado, modo == "4bits" ? 16 : 256);
            }
            else
            {
                if (tr.Length > 0)
                {
                    problemas.Add($"'{o.Nome}': a transparência \"mistura\" pede a textura quadrada (lado potência de 2, até 256) e com até 256 cores; {o.Textura} vai pela pixelização e fica opaca.");
                    tr = "";
                }
                int lado = 8;
                while (lado < 256 && lado * 2 <= Math.Max(bmp.Width, bmp.Height)) lado *= 2;
                if (lado2) lado = bmp.Width;
                // em 4 bits: 16 cores com o pontilhado ordenado (Bayer 4x4), que troca as faixas de cor por um padrão fino
                // com "paleta": "lab", as k-médias no CIELAB e o Floyd–Steinberg (Ps2Paleta) nas duas profundidades
                if (modoPaleta == "lab") img = Ps2Paleta.Pixelar(dados, lado, modo == "4bits" ? 16 : 256, floyd: true);
                else img = modo == "4bits" ? IaPosProcesso.Pixelate(dados, lado, 16, dither: true) : IaPosProcesso.Pixelate(dados, lado, 256);
            }
        }
        catch (Exception e) when (e is InvalidDataException or ArgumentException)
        {
            problemas.Add($"'{o.Nome}': a textura {o.Textura} não abre ({e.Message}); o objeto fica só com as cores.");
            return null;
        }
        var paleta = new List<RgbaColor>();
        var indiceDe = new Dictionary<(byte, byte, byte, byte), byte>();
        var idx = new byte[img.Width * img.Height];
        for (int i = 0; i < idx.Length; i++)
        {
            RgbaColor c = img.Pixels[i];
            byte a = tr.Length > 0 ? c.A : (byte)255;
            if (!indiceDe.TryGetValue((c.R, c.G, c.B, a), out byte k))
            {
                k = (byte)paleta.Count;
                indiceDe[(c.R, c.G, c.B, a)] = k;
                paleta.Add(new RgbaColor(c.R, c.G, c.B, a));
            }
            idx[i] = k;
        }
        // o alfa 0x80 é o 1,0 do GS (a cor da textura sem mudar). HE4: no recorte, o alfa abaixo da metade vira 0 (buraco) e o
        // resto 0x80; na mistura, o alfa da imagem na escala do GS (0 a 0x80)
        uint Alfa(byte a) => tr == "recorte" ? (a < 128 ? 0u : 0x80u) : tr == "mistura" ? (uint)((a * 128 + 127) / 255) : 0x80u;
        uint Cor(RgbaColor c) => c.R | ((uint)c.G << 8) | ((uint)c.B << 16) | (Alfa(c.A) << 24);
        if (modo != "8bits" && paleta.Count <= 16)
        {
            var clut4 = new uint[16];
            for (int i = 0; i < paleta.Count; i++) clut4[i] = Cor(paleta[i]);
            var idx4 = new byte[idx.Length / 2];
            for (int i = 0; i < idx4.Length; i++) idx4[i] = (byte)(idx[2 * i] | (idx[2 * i + 1] << 4));
            return new Ps2Textura(img.Width, idx4, clut4, 4);
        }
        var clut = new uint[256];
        for (int i = 0; i < paleta.Count; i++) clut[PosicaoClut(i)] = Cor(paleta[i]);
        return new Ps2Textura(img.Width, idx, clut);
    }

    /// <summary>
    /// DT-446: quantiza qualquer PNG (mesmo &gt;256 px, não quadrado ou true-color) preservando recorte por alfa:
    /// entrada 0 da paleta fica transparente (alfa 0x00 no GS); demais entradas recebem as cores opacas com alfa 0x80.
    /// </summary>
    private static Ps2Textura QuantizarComRecorte(SkiaSharp.SKBitmap raw, int lado, int maxCores)
    {
        using SkiaSharp.SKBitmap bmp = (raw.Width == lado && raw.Height == lado)
            ? raw.Copy()
            : raw.Resize(new SkiaSharp.SKImageInfo(lado, lado, SkiaSharp.SKColorType.Rgba8888, SkiaSharp.SKAlphaType.Unpremul), SkiaSharp.SKFilterQuality.Medium);

        int n = lado * lado;
        SkiaSharp.SKColor[] pixels = bmp.Pixels;
        var opacos = new List<SkiaSharp.SKColor>(n);
        for (int i = 0; i < n; i++)
            if (pixels[i].Alpha >= 128) opacos.Add(pixels[i]);

        int maxOpacas = Math.Max(1, maxCores - 1);
        var paletaOpaca = new List<(byte R, byte G, byte B)>(maxOpacas);
        if (opacos.Count > 0)
        {
            // Median cut enxuto sobre os pixels opacos (preserva tons de folha/grade/cabelo sem misturar com o fundo transparente)
            var caixas = new List<List<SkiaSharp.SKColor>> { opacos };
            while (caixas.Count < maxOpacas)
            {
                int bestIdx = -1, bestRange = 0, bestCh = 0;
                for (int bi = 0; bi < caixas.Count; bi++)
                {
                    var bx = caixas[bi];
                    if (bx.Count < 2) continue;
                    int rMin = 255, rMax = 0, gMin = 255, gMax = 0, bMin = 255, bMax = 0;
                    foreach (var c in bx)
                    {
                        if (c.Red < rMin) rMin = c.Red; if (c.Red > rMax) rMax = c.Red;
                        if (c.Green < gMin) gMin = c.Green; if (c.Green > gMax) gMax = c.Green;
                        if (c.Blue < bMin) bMin = c.Blue; if (c.Blue > bMax) bMax = c.Blue;
                    }
                    int dr = rMax - rMin, dg = gMax - gMin, db = bMax - bMin;
                    int mr = Math.Max(dr, Math.Max(dg, db));
                    if (mr > bestRange)
                    {
                        bestRange = mr;
                        bestIdx = bi;
                        bestCh = dr >= dg && dr >= db ? 0 : (dg >= db ? 1 : 2);
                    }
                }
                if (bestIdx < 0 || bestRange == 0) break;
                var alvo = caixas[bestIdx];
                alvo.Sort((a, b) => bestCh == 0 ? a.Red.CompareTo(b.Red) : (bestCh == 1 ? a.Green.CompareTo(b.Green) : a.Blue.CompareTo(b.Blue)));
                int meio = alvo.Count / 2;
                var dir = alvo.GetRange(meio, alvo.Count - meio);
                alvo.RemoveRange(meio, alvo.Count - meio);
                caixas.Add(dir);
            }
            foreach (var bx in caixas)
            {
                long sr = 0, sg = 0, sb = 0;
                foreach (var c in bx) { sr += c.Red; sg += c.Green; sb += c.Blue; }
                paletaOpaca.Add(((byte)(sr / bx.Count), (byte)(sg / bx.Count), (byte)(sb / bx.Count)));
            }
        }

        var idx = new byte[n];
        for (int i = 0; i < n; i++)
        {
            var p = pixels[i];
            if (p.Alpha < 128 || paletaOpaca.Count == 0)
            {
                idx[i] = 0;
                continue;
            }
            int best = 0;
            int bestD = int.MaxValue;
            for (int k = 0; k < paletaOpaca.Count; k++)
            {
                var c = paletaOpaca[k];
                int dr = p.Red - c.R, dg = p.Green - c.G, db = p.Blue - c.B;
                int d = dr * dr + dg * dg + db * db;
                if (d < bestD) { bestD = d; best = k; }
            }
            idx[i] = (byte)(best + 1);
        }

        if (maxCores <= 16)
        {
            var clut4 = new uint[16];
            clut4[0] = 0u; // transparente (alfa 0x00 no GS)
            for (int k = 0; k < paletaOpaca.Count && k < 15; k++)
            {
                var c = paletaOpaca[k];
                clut4[k + 1] = c.R | ((uint)c.G << 8) | ((uint)c.B << 16) | (0x80u << 24);
            }
            var idx4 = new byte[idx.Length / 2];
            for (int i = 0; i < idx4.Length; i++) idx4[i] = (byte)(idx[2 * i] | (idx[2 * i + 1] << 4));
            return new Ps2Textura(lado, idx4, clut4, 4);
        }
        var clut8 = new uint[256];
        clut8[PosicaoClut(0)] = 0u; // transparente (alfa 0x00 no GS)
        for (int k = 0; k < paletaOpaca.Count && k < 255; k++)
        {
            var c = paletaOpaca[k];
            clut8[PosicaoClut(k + 1)] = c.R | ((uint)c.G << 8) | ((uint)c.B << 16) | (0x80u << 24);
        }
        return new Ps2Textura(lado, idx, clut8, 8);
    }

    private static string Num(float v) => v.ToString("0.0###", CultureInfo.InvariantCulture) + "f";

    internal static string CString(string s)
    {
        var sb = new StringBuilder();
        foreach (char c in s.Normalize(NormalizationForm.FormD))
        {
            if (c is >= ' ' and <= '~' && c != '"' && c != '\\') sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>Um objeto que vai para o jogo: o nome, a malha (com S/T se tiver textura) e a textura de 8 bits.</summary>
    public sealed record Ps2ModeloColetado(string Nome, Ps2Malha Malha, Ps2Textura? Textura, IReadOnlyList<float[]>? Colisao = null, bool LotePronto = false,
                                           bool Mipmap = false);

    /// <summary>Um som que vai para o jogo: "objeto/fala", o formato do audsrv, a taxa e as amostras.</summary>
    public sealed record Ps2SomColetado(string Nome, byte[] Apcm, int Taxa, int Amostras);

    /// <summary>
    /// GP7 (20/11/2026): o <see cref="Ps2Espalhar.ConferirAssentamento"/> com o terreno, os spawns e o raio da base de
    /// cada objeto usado na cena (a metade do maior lado da malha no chão, como o 🌱 Espalhar mede).
    /// </summary>
    public static List<string> ConferirAssentamento(string projectDir, IReadOnlyList<SalaCena> salas)
    {
        var usados = new HashSet<string>(salas.SelectMany(s => s.Objetos).Select(o => o.Modelo), StringComparer.Ordinal);
        var raios = new Dictionary<string, float>(StringComparer.Ordinal);
        foreach ((string dir, IaObjeto o) in ObjetosIa(projectDir, null))
        {
            if (!usados.Contains(o.Nome) || raios.ContainsKey(o.Nome)) continue;
            Ps2Malha? m;
            try { m = MalhaDoObjeto(dir, o); }
            catch (Exception e) when (e is IOException or InvalidDataException or FormatException) { continue; }
            if (m == null || m.Pos.Count == 0) continue;
            float x0 = m.Pos.Min(p => p.X), x1 = m.Pos.Max(p => p.X), z0 = m.Pos.Min(p => p.Z), z1 = m.Pos.Max(p => p.Z);
            raios[o.Nome] = Math.Max(0.05f, Math.Max(x1 - x0, z1 - z0) / 2);
        }
        List<PontoSpawn> spawns;
        try { spawns = Ps2Spawns.Ler(projectDir); }
        catch (Exception e) when (e is IOException or JsonException) { spawns = []; }
        return Ps2Espalhar.ConferirAssentamento(salas, Ps2Terreno.Ler(projectDir, []), raios, spawns);
    }

    /// <summary>Os nomes dos objetos da Produção IA do projeto que já têm malha (os que o ps2.objeto e a cena usam).</summary>
    public static List<string> NomesModelos(string projectDir) =>
        [.. ObjetosIa(projectDir, null).Where(x => x.Objeto.Malha.Length > 0 && x.Objeto.Personagem.Length == 0 && File.Exists(Path.Combine(x.Dir, x.Objeto.Malha))).Select(x => x.Objeto.Nome)];

    private static IEnumerable<(string Dir, IaObjeto Objeto)> ObjetosIa(string projectDir, List<string>? problemas)
    {
        string root = IaOrquestrador.PastaIa(projectDir);
        if (!Directory.Exists(root)) yield break;
        foreach (string dir in Directory.GetDirectories(root).Order(StringComparer.Ordinal))
        {
            if (!File.Exists(Path.Combine(dir, IaObjeto.FileName))) continue;
            IaObjeto? o = null;
            try
            {
                o = IaObjeto.Load(dir);
            }
            catch (JsonException)
            {
                problemas?.Add($"assets/ia/{Path.GetFileName(dir)}: objeto.json quebrado; ficou de fora.");
            }
            if (o != null) yield return (dir, o);
        }
    }

    /// <summary>
    /// Os objetos da Produção IA do projeto (<c>assets/ia</c>, os que já têm malha) que cabem no jogo: até
    /// <see cref="MaxVertsModelos"/> vértices e <see cref="MaxModelos"/> objetos (o que passar fica de fora) e
    /// <see cref="TexturasBytesMax"/> bytes de textura (o que passar fica só com as cores), com o motivo em problemas.
    /// </summary>
    public static List<Ps2ModeloColetado> ColetarModelos(string projectDir, List<string> problemas)
    {
        var r = new List<Ps2ModeloColetado>();
        int total = 0, texBytes = 0, maxModelos = MaxModelosDo(projectDir);
        // HE2 etapa 2: no modo sala os vértices e as texturas são de uma sala por vez (a engine confere ao montar a sala:
        // o aviso dos objetos que ficaram de fora e a linha PACOTESALA); o jogo inteiro não soma contra o limite de uma sala
        bool porSala = (Info(projectDir)?.PacoteSalaKb ?? 0) > 0;
        // HE2: a textura igual à de um objeto anterior (o mesmo material em células) é a mesma instância e conta uma vez só
        var texturas = new List<Ps2Textura>();
        string modo = (Info(projectDir)?.Texturas ?? "auto").Trim().ToLowerInvariant();
        if (!TexturasModos.Contains(modo))
        {
            problemas.Add($"ps2projeto.json: \"texturas\": \"{modo}\" não existe; use {string.Join(", ", TexturasModos)}. Vai como \"auto\".");
            modo = "auto";
        }
        string paleta = (Info(projectDir)?.Paleta ?? "rgb").Trim().ToLowerInvariant();
        if (paleta != "rgb" && paleta != "lab")
        {
            problemas.Add($"ps2projeto.json: \"paleta\": \"{paleta}\" não existe; use rgb ou lab. Vai como \"rgb\".");
            paleta = "rgb";
        }
        foreach (var (dir, o) in ObjetosIa(projectDir, problemas))
        {
            if (o.Personagem.Length > 0) continue; // o personagem por IA (com esqueleto) entra como jogador ou ator, não como objeto parado
            Ps2Textura? tex = TexturaDoObjeto(dir, o, problemas, modo, paleta);
            Ps2Textura? repetida = tex == null ? null : texturas.Find(t => t.Lado == tex.Lado && t.Bits == tex.Bits &&
                t.Indices.AsSpan().SequenceEqual(tex.Indices) && t.Clut.AsSpan().SequenceEqual(tex.Clut));
            if (repetida != null) tex = repetida;
            else if (tex != null && !porSala && texBytes + tex.BytesVram > TexturasBytesMax)
            {
                problemas.Add($"'{o.Nome}' fica sem textura: as texturas passariam de {TexturasBytesMax} bytes da VRAM.");
                tex = null;
            }
            if (MalhaDoObjeto(dir, o, tex != null) is not { } m) continue;
            if (r.Count >= maxModelos)
            {
                problemas.Add($"'{o.Nome}' ficou de fora: o jogo aceita até {maxModelos} objetos (o \"modelosMax\" do ps2projeto.json).");
                continue;
            }
            if (!porSala && total + m.Pos.Count > MaxVertsModelos)
            {
                problemas.Add($"'{o.Nome}' ficou de fora: os modelos passariam de {MaxVertsModelos} vértices.");
                continue;
            }
            if (tex == null || m.St == null) tex = null;
            else if (repetida == null)
            {
                texBytes += tex.BytesVram;
                texturas.Add(tex);
            }
            // as caixas de colisão do colisao.json (DT-112), levadas para a caixa do modelo como ele saiu agora
            List<float[]>? col = null;
            var rampasMalha = new List<float[]>();
            if (Modelagem.Ps2Colisao.Ler(dir, problemas) is { Caixas.Count: > 0 } cd && m.Pos.Count > 0)
            {
                var mn = new Vector3(m.Pos.Min(p => p.X), m.Pos.Min(p => p.Y), m.Pos.Min(p => p.Z));
                var mx = new Vector3(m.Pos.Max(p => p.X), m.Pos.Max(p => p.Y), m.Pos.Max(p => p.Z));
                col = Modelagem.Ps2Colisao.Ajustar(cd, mn, mx);
            }
            else if (Modelagem.Ps2Colisao.DaMalha(m.Pos, out string? semCaixas, rampasMalha) is { } daMalha)
                col = [.. daMalha, .. rampasMalha]; // MJ5: as caixas da própria malha; MJ5c: e as rampas (7 números, o sentido no fim)
            else if (semCaixas != null)
                problemas.Add($"'{o.Nome}': {semCaixas}.");
            r.Add(new Ps2ModeloColetado(o.Nome, m, tex, col, o.LotePronto, o.Mipmap));
            total += m.Pos.Count;
        }
        return r;
    }

    /// <summary>
    /// Gera <c>src/modelos_ia.c</c>: os objetos de <see cref="ColetarModelos"/> em triângulos soltos com a cor de cada
    /// vértice e, se o objeto tem textura, o S,T de cada vértice, a textura de 8 bits e a paleta. Devolve quantos entraram.
    /// </summary>
    public static int GerarModelos(string projectDir, List<string> problemas) => GerarModelos(projectDir, problemas, out _, out _);

    /// <summary>
    /// O <see cref="GerarModelos(string, List{string})"/> que devolve também a tabela da oclusão do terreno (DT-200; o C
    /// para o fim do terreno_ia.c, que o <see cref="Ps2Terreno.Gerar"/> grava; vazio sem a oclusão) e os bytes de VRAM das
    /// texturas (cada textura uma vez: a repetida usa a mesma, HE2), para o <see cref="TelaEscolhida"/> (MJ2).
    /// </summary>
    public static int GerarModelos(string projectDir, List<string> problemas, out string oclusaoTerreno, out int texturasVram)
    {
        oclusaoTerreno = Ps2Oclusao.CTerreno([]);
        var sb = new StringBuilder();
        sb.Append("/* AUTO-GERADO pelo PS1 Engine Studio (Ps2Projeto.GerarModelos): os objetos da Produção IA (assets/ia). Não edite. */\n");
        sb.Append("#include \"modelos_ia.h\"\n\n");
        var entradas = new List<string>();
        var colisoes = new StringBuilder();
        var colEntradas = new List<string>();
        int i = 0;
        var texIndice = new Dictionary<Ps2Textura, int>(ReferenceEqualityComparer.Instance);
        List<Ps2ModeloColetado> coletados = ColetarModelos(projectDir, problemas);
        string? hdrCol = ResolverHeader(projectDir, "modelos_ia.h");
        bool hdrRampas = hdrCol != null && File.ReadAllText(hdrCol).Contains("*rampas;", StringComparison.Ordinal);
        foreach (Ps2ModeloColetado c in coletados)
        {
            if (c.Colisao is { Count: > 0 } col)
            {
                colisoes.Append(CultureInfo.InvariantCulture, $"static const float s_caixas{colEntradas.Count}[] = {{");
                colisoes.Append(string.Join(",", col.SelectMany(k => k.Take(6)).Select(Num)));
                colisoes.Append("};\n");
                // MJ5c: o sentido de cada caixa (0 = comum), só com rampa e com o modelos_ia.h que tem o campo
                string rampas = hdrRampas ? ", 0" : ""; // o -Wextra cobra o campo em toda entrada
                if (col.Any(k => k.Length > 6 && k[6] > 0) && hdrRampas)
                {
                    colisoes.Append(CultureInfo.InvariantCulture, $"static const unsigned char s_rampas{colEntradas.Count}[] = {{");
                    colisoes.Append(string.Join(",", col.Select(k => k.Length > 6 ? ((int)k[6]).ToString(CultureInfo.InvariantCulture) : "0")));
                    colisoes.Append("};\n");
                    rampas = string.Create(CultureInfo.InvariantCulture, $", s_rampas{colEntradas.Count}");
                }
                colEntradas.Add(string.Create(CultureInfo.InvariantCulture, $"    {{ \"{CString(c.Nome)}\", {col.Count}, s_caixas{colEntradas.Count}{rampas} }},"));
            }
            Ps2Malha m = c.Malha;
            sb.Append(CultureInfo.InvariantCulture, $"static const float s_pos{i}[] = {{");
            sb.Append(string.Join(",", m.Pos.Select(p => $"{Num(p.X)},{Num(p.Y)},{Num(p.Z)}")));
            sb.Append("};\n");
            sb.Append(CultureInfo.InvariantCulture, $"static const float s_cor{i}[] = {{");
            sb.Append(string.Join(",", m.Cor.Select(k => $"{Num(k.X)},{Num(k.Y)},{Num(k.Z)}")));
            sb.Append("};\n");
            string resto = "0, 0, 0, 0, 0";
            if (c.Textura is { } tex && m.St != null)
            {
                sb.Append(CultureInfo.InvariantCulture, $"static const float s_st{i}[] = {{");
                sb.Append(string.Join(",", m.St.Select(t => $"{Num(t.X)},{Num(t.Y)}")));
                sb.Append("};\n");
                // HE2: a mesma textura de um objeto anterior (o ColetarModelos dá a mesma instância) usa as tabelas dele
                int t0 = texIndice.TryGetValue(tex, out int ja) ? ja : texIndice[tex] = i;
                if (t0 == i)
                {
                    sb.Append(CultureInfo.InvariantCulture, $"static const unsigned char s_tex{i}[] __attribute__((aligned(16))) = {{");
                    sb.Append(string.Join(",", tex.Indices.Select(b => b.ToString(CultureInfo.InvariantCulture))));
                    sb.Append("};\n");
                    sb.Append(CultureInfo.InvariantCulture, $"static const unsigned int s_clut{i}[{tex.Clut.Length}] __attribute__((aligned(16))) = {{");
                    sb.Append(string.Join(",", tex.Clut.Select(k => "0x" + k.ToString("X8", CultureInfo.InvariantCulture) + "u")));
                    sb.Append("};\n");
                }
                resto = string.Create(CultureInfo.InvariantCulture, $"s_st{i}, {tex.Lado}, s_tex{t0}, s_clut{t0}, {tex.Bits}");
            }
            entradas.Add(string.Create(CultureInfo.InvariantCulture, $"    {{ \"{CString(c.Nome)}\", {m.Pos.Count}, s_pos{i}, s_cor{i}, {resto} }},"));
            i++;
        }
        sb.Append(CultureInfo.InvariantCulture, $"\nconst Ps2ModeloIa g_ModelosIa[{Math.Max(1, entradas.Count)}] = {{\n");
        sb.Append(entradas.Count == 0 ? "    { \"\", 0, 0, 0, 0, 0, 0, 0, 0 },\n" : string.Join("\n", entradas) + "\n");
        sb.Append(CultureInfo.InvariantCulture, $"}};\nconst int g_ModelosIaCount = {entradas.Count};\n");
        Directory.CreateDirectory(Path.Combine(projectDir, "src"));
        File.WriteAllText(Path.Combine(projectDir, "src", "modelos_ia.c"), sb.ToString());
        // as caixas de colisão dos modelos (DT-112): um arquivo à parte, embutido também no build do disco
        var sc = new StringBuilder();
        sc.Append("/* AUTO-GERADO pelo PS1 Engine Studio (Ps2Projeto.GerarModelos): as caixas de colisão dos modelos (o colisao.json). Não edite. */\n");
        sc.Append("#include \"modelos_ia.h\"\n\n");
        sc.Append(colisoes);
        sc.Append(CultureInfo.InvariantCulture, $"\nconst Ps2ColisaoIa g_ColisoesIa[{Math.Max(1, colEntradas.Count)}] = {{\n");
        sc.Append(colEntradas.Count == 0 ? (hdrRampas ? "    { \"\", 0, 0, 0 },\n" : "    { \"\", 0, 0 },\n") : string.Join("\n", colEntradas) + "\n");
        sc.Append(CultureInfo.InvariantCulture, $"}};\nconst int g_ColisoesIaCount = {colEntradas.Count};\n");
        // a oclusão de ambiente das salas (item 52a): no mesmo arquivo, que vai também no build do disco (o mundo.c acha os
        // símbolos fracos; o modelos_ia.h de uma engine antiga nem os declara, então só entra com o modelos_ia.h novo)
        string? hdr = ResolverHeader(projectDir, "modelos_ia.h");
        if (hdr != null && File.ReadAllText(hdr).Contains("Ps2OclusaoIa", StringComparison.Ordinal))
        {
            var ao = Ps2Oclusao.GerarTudo(projectDir, coletados, problemas);
            sc.Append(ao.C);
            oclusaoTerreno = ao.CTerreno;
        }
        string? hdrBb = ResolverHeader(projectDir, "blinn_bump_ps2.h");
        if (hdrBb != null && File.ReadAllText(hdrBb).Contains("Ps2NormalIa", StringComparison.Ordinal))
        {
            var nm = Ps2BlinnBump.GerarTabelaNormaisC(projectDir, coletados.Select(c => c.Nome));
            sc.Append(nm.C);
        }
        File.WriteAllText(Path.Combine(projectDir, "src", "colisoes_ia.c"), sc.ToString());
        texturasVram = texIndice.Keys.Sum(t => t.BytesVram);
        return entradas.Count;
    }

    /// <summary>
    /// MJ2 (27/11/2026): a tela que o build usa. Com "32" e as texturas acima da VRAM que sobra nela
    /// (<see cref="Ps2Orcamento.VramLivre"/>), o build liga a de 16 bits sozinho (sobra ~2,4 MB) e diz no motivo; o que
    /// ainda passar vai pelo anel de texturas, que a engine já liga sozinha (ANEL=auto). O "16" do projeto e o ps2gl (que
    /// não tem a de 16) ficam como estão.
    /// </summary>
    public static string TelaEscolhida(string tela, string desenho, int texturasVram, out string? motivo)
    {
        motivo = null;
        int livre32 = Ps2Orcamento.VramLivre("32");
        if (tela != "32" || desenho == "ps2gl" || texturasVram <= livre32) return tela;
        motivo = $"as texturas ({texturasVram / 1024} KB) passam da VRAM que sobra na tela de 32 bits ({livre32 / 1024} KB): o build liga a tela de 16 bits" +
                 (texturasVram > Ps2Orcamento.VramLivre("16") ? "; o que ainda passar vai pelo anel de texturas (mais lento)" : "");
        return "16";
    }

    // ------------------------------------------------------------------ sons da Produção IA -> C

    /// <summary>Sons no jogo (o SONS_MAX do som.h).</summary>
    public const int MaxSons = 64;

    /// <summary>RAM de som (SPU2, 2 MB) que os sons podem usar, com folga para a área do próprio SPU2 e do audsrv.</summary>
    public const int SonsBytesMax = 1_500_000;

    /// <summary>
    /// Um VAG (cabeçalho de 48 bytes, big-endian: "VAGp", versão, reservado, bytes de dados, taxa) vira o formato do
    /// audsrv do ps2sdk: cabeçalho de 16 bytes little-endian ("APCM", versão 1, canais 1, laço 0, reservado 0, pitch =
    /// taxa x 4096 / 48000, amostras = blocos x 28) e os mesmos blocos ADPCM de 16 bytes (o SPU2 usa o ADPCM do SPU do
    /// PS1). Devolve null se não for um VAG válido. Ver ps2sdk tools/adpenc e iop/sound/audsrv/src/adpcm.c.
    /// </summary>
    public static (byte[] Apcm, int Taxa, int Amostras)? VagParaApcm(byte[] vag)
    {
        if (vag.Length < 64 || vag[0] != 'V' || vag[1] != 'A' || vag[2] != 'G' || vag[3] != 'p') return null;
        uint dados = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(vag.AsSpan(12));
        uint taxa = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(vag.AsSpan(16));
        if (dados == 0 || dados % 16 != 0 || 48 + dados > vag.Length || taxa is < 1000 or > 48000) return null;
        int amostras = (int)(dados / 16 * 28);
        var apcm = new byte[16 + dados];
        "APCM"u8.CopyTo(apcm);
        apcm[4] = 1; // versão
        apcm[5] = 1; // canais
        apcm[6] = 0; // sem laço
        apcm[7] = 0;
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(apcm.AsSpan(8), taxa * 4096 / 48000);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(apcm.AsSpan(12), (uint)amostras);
        vag.AsSpan(48, (int)dados).CopyTo(apcm.AsSpan(16));
        return (apcm, (int)taxa, amostras);
    }

    /// <summary>A pasta dos efeitos sonoros do projeto (os sintetizados pelo Studio e os .vag postos à mão).</summary>
    public const string PastaSons = "assets/sons";

    /// <summary>A taxa dos efeitos sintetizados no PS2 (a mesma dos efeitos do PS1).</summary>
    public const int TaxaEfeitos = 22050;

    /// <summary>
    /// Um efeito do sintetizador próprio (<see cref="Audio.SoundSynth"/>, item 42b) para o jogo: o som é feito a 44100 Hz,
    /// vai para <see cref="TaxaEfeitos"/> e para VAG, e fica em <c>assets/sons/&lt;id&gt;.vag</c> (o <see cref="ColetarSons"/>
    /// o põe depois das falas da Produção IA). Devolve o caminho do arquivo.
    /// </summary>
    public static string AdicionarSomSintetizado(string projectDir, string presetId)
    {
        short[] pcm = Audio.SoundSynth.Generate(presetId);
        short[] baixo = Audio.GameSounds.Resample(pcm, Audio.SoundSynth.Rate, TaxaEfeitos);
        string dir = Path.Combine(projectDir, "assets", "sons");
        Directory.CreateDirectory(dir);
        string arq = Path.Combine(dir, presetId + ".vag");
        File.WriteAllBytes(arq, Assets.Audio.VagAdpcmEncoder.Encode(baixo, TaxaEfeitos, presetId.ToUpperInvariant()));
        return arq;
    }

    /// <summary>
    /// Um laço de ambiente do sintetizador próprio (<see cref="Audio.AmbienteSynth"/>, item 49j) para o jogo: vai para
    /// <see cref="TaxaEfeitos"/> e VAG em <c>assets/sons/amb_&lt;id&gt;.vag</c> (no jogo, "sons/amb_&lt;id&gt;"). Devolve o caminho.
    /// </summary>
    public static string AdicionarAmbiente(string projectDir, string id)
    {
        short[] pcm = Audio.AmbienteSynth.Generate(id);
        short[] baixo = Audio.GameSounds.Resample(pcm, Audio.AmbienteSynth.Rate, TaxaEfeitos);
        string dir = Path.Combine(projectDir, "assets", "sons");
        Directory.CreateDirectory(dir);
        string arq = Path.Combine(dir, "amb_" + id + ".vag");
        File.WriteAllBytes(arq, Assets.Audio.VagAdpcmEncoder.Encode(baixo, TaxaEfeitos, ("AMB_" + id).ToUpperInvariant()));
        return arq;
    }

    /// <summary>Os efeitos de <see cref="PastaSons"/> (o nome do arquivo sem o .vag), em ordem alfabética.</summary>
    /// <summary>O sufixo do nome da cópia abafada de um som no jogo (som.c procura "&lt;nome&gt;~", DT-181).</summary>
    public const string SomAbafadoSufixo = "~";

    public static List<string> ListarSons(string projectDir)
    {
        string dir = Path.Combine(projectDir, "assets", "sons");
        return Directory.Exists(dir)
            ? [.. Directory.GetFiles(dir, "*.vag").Select(Path.GetFileNameWithoutExtension).OfType<string>().Order(StringComparer.Ordinal)]
            : [];
    }

    /// <summary>
    /// Os sons do jogo no formato do audsrv: primeiro as falas da Produção IA que já têm voz (o VAG da esteira), depois os
    /// efeitos de <see cref="PastaSons"/> (o nome no jogo é "sons/&lt;nome&gt;"), até <see cref="MaxSons"/> sons e
    /// <see cref="SonsBytesMax"/> bytes da RAM de som (o que passar fica de fora, com o motivo).
    /// </summary>
    public static List<Ps2SomColetado> ColetarSons(string projectDir, List<string> problemas)
    {
        var r = new List<Ps2SomColetado>();
        int bytes = 0;
        void Por(string nome, string arquivo, string rotulo)
        {
            if (VagParaApcm(File.ReadAllBytes(arquivo)) is not { } s)
            {
                problemas.Add($"'{nome}': {rotulo} não é um VAG válido; ficou de fora.");
                return;
            }
            if (r.Count >= MaxSons)
            {
                problemas.Add($"'{nome}' ficou de fora: o jogo aceita até {MaxSons} sons.");
                return;
            }
            if (bytes + s.Apcm.Length - 16 > SonsBytesMax)
            {
                problemas.Add($"'{nome}' ficou de fora: os sons passariam de {SonsBytesMax} bytes da RAM de som.");
                return;
            }
            r.Add(new Ps2SomColetado(nome, s.Apcm, s.Taxa, s.Amostras));
            bytes += s.Apcm.Length - 16;
        }
        foreach (var (dir, o) in ObjetosIa(projectDir, null)) // o ColetarModelos já avisa do objeto.json quebrado
        {
            foreach (IaFala f in o.Falas)
            {
                if (f.Vag.Length == 0 || !File.Exists(Path.Combine(dir, f.Vag))) continue;
                Por($"{o.Nome}/{f.Id}", Path.Combine(dir, f.Vag), f.Vag);
            }
        }
        HashSet<string> abafados = [.. Info(projectDir)?.SonsAbafados ?? []];
        foreach (string nome in ListarSons(projectDir))
        {
            string vag = Path.Combine(projectDir, "assets", "sons", nome + ".vag");
            Por("sons/" + nome, vag, nome + ".vag");
            if (!abafados.Contains(nome)) continue;
            // a cópia abafada (DT-181): o mesmo som com o passa-baixa, feita aqui no PC
            try
            {
                string tmp = Path.Combine(Path.GetTempPath(), $"ps2abafado_{Guid.NewGuid():N}.vag");
                File.WriteAllBytes(tmp, Audio.GameSounds.AbafarVag(File.ReadAllBytes(vag), nome.Length > 6 ? nome[..6] : nome));
                try
                {
                    Por("sons/" + nome + SomAbafadoSufixo, tmp, nome + ".vag (a cópia abafada)");
                }
                finally
                {
                    File.Delete(tmp);
                }
            }
            catch (InvalidDataException ex)
            {
                problemas.Add($"'sons/{nome}': a cópia abafada não saiu: {ex.Message}");
            }
        }
        foreach (string nome in abafados.Where(n => !ListarSons(projectDir).Contains(n)))
            problemas.Add($"sonsAbafados: '{nome}' não está em assets/sons.");
        return r;
    }

    /// <summary>Gera <c>src/sons_ia.c</c> com os sons de <see cref="ColetarSons"/>. Devolve quantos entraram.</summary>
    public static int GerarSons(string projectDir, List<string> problemas)
    {
        var sb = new StringBuilder();
        sb.Append("/* AUTO-GERADO pelo PS1 Engine Studio (Ps2Projeto.GerarSons): as falas da Produção IA (assets/ia). Não edite. */\n");
        sb.Append("#include \"som.h\"\n\n");
        var entradas = new List<string>();
        foreach (Ps2SomColetado s in ColetarSons(projectDir, problemas))
        {
            int i = entradas.Count;
            sb.Append(CultureInfo.InvariantCulture, $"static const unsigned char s_som{i}[] __attribute__((aligned(64))) = {{");
            sb.Append(string.Join(",", s.Apcm.Select(b => b.ToString(CultureInfo.InvariantCulture))));
            sb.Append("};\n");
            entradas.Add(string.Create(CultureInfo.InvariantCulture, $"    {{ \"{CString(s.Nome)}\", s_som{i}, {s.Apcm.Length}, {s.Taxa}, {s.Amostras} }},"));
        }
        sb.Append(CultureInfo.InvariantCulture, $"\nconst Ps2SomIa g_SonsIa[{Math.Max(1, entradas.Count)}] = {{\n");
        sb.Append(entradas.Count == 0 ? "    { \"\", 0, 0, 0, 0 },\n" : string.Join("\n", entradas) + "\n");
        sb.Append(CultureInfo.InvariantCulture, $"}};\nconst int g_SonsIaCount = {entradas.Count};\n");
        Directory.CreateDirectory(Path.Combine(projectDir, "src"));
        File.WriteAllText(Path.Combine(projectDir, "src", "sons_ia.c"), sb.ToString());
        return entradas.Count;
    }

    // ------------------------------------------------------------------ o lip-sync das falas (item 52b)

    /// <summary>
    /// As falas que ganham a tabela do lip-sync: cada fala da Produção IA com voz (o nome é o do som no jogo,
    /// "objeto/fala"; a tabela sai do .wav da fala, o do Kokoro, ou do .vag) e cada .vag da pasta <c>disco/</c> (o caminho
    /// no disco, "VOZ/FAROL1.VAG", o que o <c>ps2.voz</c> recebe).
    /// </summary>
    public static List<(string Nome, string Fonte)> FalasBoca(string projectDir)
    {
        var r = new List<(string, string)>();
        foreach (var (dir, o) in ObjetosIa(projectDir, null))
        {
            foreach (IaFala f in o.Falas)
            {
                if (f.Vag.Length == 0 || !File.Exists(Path.Combine(dir, f.Vag))) continue;
                string fonte = f.Wav.Length > 0 && File.Exists(Path.Combine(dir, f.Wav)) ? Path.Combine(dir, f.Wav) : Path.Combine(dir, f.Vag);
                r.Add(($"{o.Nome}/{f.Id}", fonte));
            }
        }
        string disco = Path.Combine(projectDir, "disco");
        if (Directory.Exists(disco))
        {
            foreach (string f in Directory.EnumerateFiles(disco, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            {
                if (!f.EndsWith(".vag", StringComparison.OrdinalIgnoreCase)) continue;
                r.Add((Path.GetRelativePath(disco, f).Replace('\\', '/').ToUpperInvariant(), f));
            }
        }
        return r;
    }

    /// <summary>Gera <c>src/boca_ia.c</c> (boca.h da engine) com a tabela de cada fala de <see cref="FalasBoca"/>. Devolve quantas.</summary>
    public static int GerarBoca(string projectDir, List<string> problemas)
    {
        var sb = new StringBuilder();
        sb.Append("/* AUTO-GERADO pelo PS1 Engine Studio (Ps2Projeto.GerarBoca): o lip-sync das falas (item 52b, Core/Audio/LipSync.cs). Não edite. */\n");
        sb.Append("#include \"boca.h\"\n\n");
        var entradas = new List<string>();
        foreach (var (nome, fonte) in FalasBoca(projectDir))
        {
            byte[] t;
            try
            {
                t = Audio.LipSync.TabelaDoArquivo(fonte);
            }
            catch (InvalidDataException ex)
            {
                problemas.Add($"lip-sync de '{nome}': {ex.Message}");
                continue;
            }
            if (t.Length == 0) continue;
            int i = entradas.Count;
            sb.Append(CultureInfo.InvariantCulture, $"static const unsigned char s_boca{i}[{t.Length}] = {{\n    {Audio.LipSync.ComoC(t)}\n}};\n");
            entradas.Add(string.Create(CultureInfo.InvariantCulture, $"    {{ \"{CString(nome)}\", {t.Length}, s_boca{i} }},"));
        }
        sb.Append(CultureInfo.InvariantCulture, $"\nconst Ps2BocaIa g_BocaIa[{Math.Max(1, entradas.Count)}] = {{\n");
        sb.Append(entradas.Count == 0 ? "    { \"\", 0, 0 },\n" : string.Join("\n", entradas) + "\n");
        sb.Append(CultureInfo.InvariantCulture, $"}};\nconst int g_BocaIaCount = {entradas.Count};\n");
        Directory.CreateDirectory(Path.Combine(projectDir, "src"));
        File.WriteAllText(Path.Combine(projectDir, "src", "boca_ia.c"), sb.ToString());
        return entradas.Count;
    }

    // ------------------------------------------------------------------ o script Lua do jogo

    /// <summary>O script do jogo no projeto e o tamanho máximo dele (o Lua roda do ELF; 64 KB de texto é muita lógica).</summary>
    public const string ArquivoScript = "scripts/jogo.lua";
    public const int ScriptMax = 64 * 1024;

    /// <summary>
    /// Gera <c>src/script_jogo.c</c> com o <c>scripts/jogo.lua</c> do projeto e os spawns do <c>spawns.json</c>
    /// (<see cref="Ps2Spawns.Lua"/>; os bytes, terminados em 0; ver <c>script.h</c>). Sem o arquivo, o script fica vazio (o jogo dá LUAJOGO SKIP). Devolve o tamanho do script.
    /// </summary>
    /// <summary>O pedaço de Lua da música do lobby (vazio sem a música ou sem a faixa em assets/musica).</summary>
    /// <summary>Os modos do item do cartão na sala de espera (DT-350), na ordem da aba: o valor do json e o do Lua.</summary>
    public static readonly (string Json, string Lua, string Rotulo)[] ModosItemSalaEspera =
    [
        ("", "texto", "Em texto, ao lado do nome"), ("3d", "3d", "Em 3D, ao lado ou na mão do personagem"), ("os_dois", "os_dois", "Os dois"),
    ];

    /// <summary>O pedaço de Lua do modo do item na sala de espera (vazio no padrão, o texto).</summary>
    public static string ItemSalaEsperaLua(string modo)
    {
        var m = ModosItemSalaEspera.FirstOrDefault(x => x.Json == (modo ?? "").Trim());
        if (m.Lua is null || m.Json.Length == 0) return "";
        return "\n-- o item do cartão na sala de espera (a aba Rede & Jogo Online, DT-350)\nlocal _iniciar_item = iniciar\nfunction iniciar(...)\n" +
               $"  ps2.online_item_modo(\"{m.Lua}\")\n  if _iniciar_item then return _iniciar_item(...) end\nend\n";
    }

    public static string MusicaLobbyLua(string faixa, string projectDir, List<string> problemas)
    {
        ArgumentNullException.ThrowIfNull(problemas);
        faixa = (faixa ?? "").Trim();
        if (faixa.Length == 0) return "";
        string pasta = Path.Combine(projectDir, Ps2Musica.PastaMusica);
        bool existe = Directory.Exists(pasta) && Directory.EnumerateFiles(pasta).Any(a => Path.GetFileNameWithoutExtension(a).Equals(faixa, StringComparison.Ordinal));
        if (!existe || !Ps2Compositor.NomeDeFaixaValido(faixa))
        {
            problemas.Add($"ps2projeto.json: a música do lobby \"{faixa}\" não está em {Ps2Musica.PastaMusica} (o lobby fica com a música do jogo).");
            return "";
        }
        return $"\n-- a música do lobby (a aba Rede & Jogo Online)\nlocal _iniciar_do_jogo = iniciar\nfunction iniciar(...)\n  ps2.musica_lobby(\"{faixa}\")\n  if _iniciar_do_jogo then return _iniciar_do_jogo(...) end\nend\n";
    }

    public static int GerarScript(string projectDir, List<string> problemas)
    {
        byte[] lua = ScriptCompleto(projectDir, problemas);
        if (lua.Length > ScriptMax)
        {
            problemas.Add($"{ArquivoScript} tem {lua.Length} bytes; o máximo é {ScriptMax}: o jogo vai sem script.");
            lua = [];
        }
        if (Array.IndexOf(lua, (byte)0) >= 0)
        {
            problemas.Add($"{ArquivoScript} tem um byte 0 (não é texto): o jogo vai sem script.");
            lua = [];
        }
        var sb = new StringBuilder();
        sb.Append("/* AUTO-GERADO pelo PS1 Engine Studio (Ps2Projeto.GerarScript): o scripts/jogo.lua do projeto. Não edite. */\n");
        sb.Append("#include \"script.h\"\n\n");
        sb.Append(CultureInfo.InvariantCulture, $"const char g_ScriptJogo[{lua.Length + 1}] = {{");
        sb.Append(string.Join(",", lua.Select(b => b.ToString(CultureInfo.InvariantCulture)).Append("0")));
        sb.Append(CultureInfo.InvariantCulture, $"}};\nconst int g_ScriptJogoTamanho = {lua.Length};\n");
        Directory.CreateDirectory(Path.Combine(projectDir, "src"));
        File.WriteAllText(Path.Combine(projectDir, "src", "script_jogo.c"), sb.ToString());
        return lua.Length;
    }

    /// <summary>
    /// O script inteiro que vai para o jogo (sem o BOM): o <c>scripts/jogo.lua</c> e, no fim, o que o Studio gera (o
    /// <c>cena_sala</c> do cena.json, o <c>spawns_sala</c> do spawns.json e as cinemáticas). O mesmo texto que o
    /// <see cref="GerarScript"/> embute e que a oclusão do PS2 (<see cref="Ps2Oclusao"/>) roda no Lua do PC.
    /// </summary>
    public static byte[] ScriptCompleto(string projectDir, List<string> problemas)
    {
        string arq = Path.Combine(projectDir, ArquivoScript);
        byte[] lua = File.Exists(arq) ? File.ReadAllBytes(arq) : [];
        if (lua.Length >= 3 && lua[0] == 0xEF && lua[1] == 0xBB && lua[2] == 0xBF) lua = lua[3..]; // o BOM do UTF-8 não é Lua
        // os módulos (item 55): os outros scripts/*.lua entram antes do jogo.lua, cada um numa função; o require do jogo devolve
        // o que o módulo devolve (o Lua do jogo não tem o package nem lê arquivos)
        string modulos = lua.Length > 0 ? ModulosLua(projectDir) : "";
        if (modulos.Length > 0) lua = [.. Encoding.UTF8.GetBytes(modulos), .. lua];
        // as salas do cena.json (item 49b): a função cena_sala vai no fim do script (incluindo sondas PRT/SH1 assadas se houver)
        List<SalaCena> salasCena = Ps2Cena.Ler(projectDir);
        List<SondaPrtAssada> sondasAssadas = Ps2RealismoEngine.LerSondasAssadas(projectDir);
        string cena = Ps2Cena.Lua(salasCena, NomesModelos(projectDir), problemas, sondasAssadas);
        if (cena.Length > 0) lua = [.. lua, .. Encoding.UTF8.GetBytes(cena)];
        // GP7 (20/11/2026): o objeto que flutua, enterra ou cobre uma porta, um item, um gatilho ou um spawn vira aviso
        if (salasCena.Count > 0) problemas.AddRange(ConferirAssentamento(projectDir, salasCena).Select(a => "Cena: " + a));
        // os spawns do spawns.json (item 41): a função spawns_sala vai no fim do script
        // MJ9: as fichas do fichas.json (a tabela FICHAS, o controlador do jogador) e os spawns completados por elas
        Fichas fichas = Ps2Fichas.Ler(projectDir, problemas);
        string luaFichas = Ps2Fichas.Lua(fichas);
        if (luaFichas.Length > 0) lua = [.. lua, .. Encoding.UTF8.GetBytes(luaFichas)];
        List<PontoSpawn> pontos = Ps2Spawns.Ler(projectDir);
        Ps2Fichas.Aplicar(pontos, fichas, problemas);
        string spawns = Ps2Spawns.Lua(pontos, problemas);
        if (spawns.Length > 0) lua = [.. lua, .. Encoding.UTF8.GetBytes(spawns)];
        // as cenas cinematográficas do cinematicas.json (item 49h): a tabela CINEMATICAS e a cinematica_tocar no fim do script
        string cines = Ps2Cinematicas.Lua(Ps2Cinematicas.Ler(projectDir), problemas);
        if (cines.Length > 0) lua = [.. lua, .. Encoding.UTF8.GetBytes(cines)];
        // a música do lobby escolhida na aba 🌐 Rede & Jogo Online (item 52): o iniciar() do jogo a liga antes de tudo
        string lobby = MusicaLobbyLua(Info(projectDir)?.MusicaLobby ?? "", projectDir, problemas);
        if (lobby.Length > 0) lua = [.. lua, .. Encoding.UTF8.GetBytes(lobby)];
        string item = ItemSalaEsperaLua(Info(projectDir)?.ItemSalaEspera ?? "");
        if (item.Length > 0) lua = [.. lua, .. Encoding.UTF8.GetBytes(item)];
        // DS11 f (20/11/2026): os idiomas do idiomas.json (a aba 🌐 Idiomas): o ps2.idioma_tabela no começo do jogo
        string idiomas = lua.Length > 0 ? Ps2Idiomas.LuaDoBuild(projectDir, problemas) : "";
        if (idiomas.Length > 0) lua = [.. lua, .. Encoding.UTF8.GetBytes(idiomas)];
        return lua;
    }

    // ------------------------------------------------------------------ os dados do jogo (item 55)

    /// <summary>A pasta dos arquivos de dados do jogo (o ps2.dados do Lua) e a pasta deles no disco.</summary>
    public const string PastaDados = "dados";
    public const string PastaDadosDisco = "DADOS";
    /// <summary>O maior arquivo de dados que vai dentro do ELF (no disco não há limite prático).</summary>
    public const int DadosMaxEmbutido = 4 * 1024 * 1024;

    /// <summary>Os arquivos de dados/ do projeto (os nomes em maiúsculas, como no disco; sem subpastas), em ordem.</summary>
    public static List<(string Nome, string Arquivo)> ArquivosDados(string projectDir, List<string>? problemas = null)
    {
        var lista = new List<(string, string)>();
        string pasta = Path.Combine(projectDir, PastaDados);
        if (!Directory.Exists(pasta)) return lista;
        foreach (string f in Directory.EnumerateFiles(pasta).Order(StringComparer.Ordinal))
        {
            string nome = Path.GetFileName(f).ToUpperInvariant();
            if (nome.Length >= 32 || nome.Any(c => c is not ((>= 'A' and <= 'Z') or (>= '0' and <= '9') or '_' or '.' or '-')))
            {
                problemas?.Add($"dados/{Path.GetFileName(f)}: o nome tem de ter só letras, números, _, - e . (até 31): fica de fora.");
                continue;
            }
            lista.Add((nome, f));
        }
        return lista;
    }

    /// <summary>
    /// Gera <c>src/dados_ia.c</c> (ver o <c>dados.h</c> da engine): no build normal, os bytes de cada arquivo de dados/
    /// dentro do ELF; no build do disco, a tabela vazia (o jogo lê DADOS/&lt;NOME&gt; do disco). Devolve os bytes.
    /// </summary>
    public static int GerarDados(string projectDir, bool disco, List<string> problemas)
    {
        ArgumentNullException.ThrowIfNull(problemas);
        List<(string Nome, string Arquivo)> arqs = ArquivosDados(projectDir, problemas);
        var sb = new StringBuilder();
        sb.Append("/* AUTO-GERADO pelo PS1 Engine Studio (Ps2Projeto.GerarDados): os arquivos da pasta dados/ do projeto. Não edite. */\n");
        sb.Append("#include \"dados.h\"\n\n");
        int total = 0, n = 0;
        var tabela = new StringBuilder();
        foreach (var (nome, arq) in arqs)
        {
            byte[] d = File.ReadAllBytes(arq);
            total += d.Length;
            if (disco) continue;
            if (d.Length > DadosMaxEmbutido)
            {
                problemas.Add($"dados/{Path.GetFileName(arq)} tem {d.Length / 1024} KB: no ELF vão até {DadosMaxEmbutido / 1024 / 1024} MB (no disco, sem limite).");
                continue;
            }
            sb.Append(CultureInfo.InvariantCulture, $"static const unsigned char s_dados{n}[{Math.Max(1, d.Length)}] __attribute__((aligned(16))) = {{");
            sb.Append(d.Length == 0 ? "0" : string.Join(",", d.Select(b => b.ToString(CultureInfo.InvariantCulture))));
            sb.Append("};\n");
            tabela.Append(CultureInfo.InvariantCulture, $"    {{ \"{nome}\", {d.Length}, s_dados{n} }},\n");
            n++;
        }
        sb.Append(CultureInfo.InvariantCulture, $"\nconst DadosIa g_DadosIa[{Math.Max(1, n)}] = {{\n");
        sb.Append(n == 0 ? "    { 0, 0, 0 },\n" : tabela.ToString());
        sb.Append(CultureInfo.InvariantCulture, $"}};\nconst int g_DadosIaCount = {n};\n");
        Directory.CreateDirectory(Path.Combine(projectDir, "src"));
        File.WriteAllText(Path.Combine(projectDir, "src", "dados_ia.c"), sb.ToString());
        return total;
    }

    /// <summary>
    /// CP1 (03/12/2026): gera <c>src/param_ia.c</c> com o bloco do <c>parametros.json</c> (o PARAM.BIN em float, as salas
    /// que o arquivo cita pelo nome; as outras ficam com o global). Sem o arquivo, o bloco vazio: o jogo fica com os padrões.
    /// Devolve o tamanho do bloco (0 = sem parâmetros).
    /// </summary>
    public static int GerarParametros(string projectDir, List<string> problemas)
    {
        byte[] bloco = [];
        if (File.Exists(Path.Combine(projectDir, Common.ParametrosDoJogo.Arquivo)))
        {
            try
            {
                var p = Common.ParametrosDoJogo.Carregar(projectDir, ps2: true);
                bloco = p.Compilar([.. p.Salas.Keys.OrderBy(s => s, StringComparer.Ordinal)]);
            }
            catch (InvalidDataException ex)
            {
                problemas.Add(ex.Message);
            }
        }
        var sb = new StringBuilder("/* Gerado pelo ps1cli (CP1): o parametros.json do projeto. Não edite. */\n#include \"param_ia.h\"\n\n");
        sb.Append(CultureInfo.InvariantCulture, $"const unsigned char g_ParamBloco[{Math.Max(1, bloco.Length)}] __attribute__((aligned(4))) = {{");
        sb.Append(bloco.Length == 0 ? "0" : string.Join(",", bloco.Select(b => b.ToString(CultureInfo.InvariantCulture))));
        sb.Append(CultureInfo.InvariantCulture, $"}};\nconst unsigned int g_ParamBlocoTam = {bloco.Length};\n");
        File.WriteAllText(Path.Combine(projectDir, "src", "param_ia.c"), sb.ToString());
        return bloco.Length;
    }

    /// <summary>
    /// Os módulos do script (item 55): cada <c>scripts/&lt;nome&gt;.lua</c> fora o jogo.lua, em ordem, como uma função que o
    /// <c>require("&lt;nome&gt;")</c> chama uma vez (o resultado fica guardado, como o require do Lua). Vazio sem módulos.
    /// As linhas do jogo.lua nos erros ficam depois das dos módulos.
    /// </summary>
    public static string ModulosLua(string projectDir)
    {
        string pasta = Path.Combine(projectDir, "scripts");
        if (!Directory.Exists(pasta)) return "";
        var mods = Directory.EnumerateFiles(pasta, "*.lua").Where(f => !Path.GetFileName(f).Equals("jogo.lua", StringComparison.OrdinalIgnoreCase))
                            .Order(StringComparer.Ordinal).ToList();
        if (mods.Count == 0) return "";
        var sb = new StringBuilder();
        sb.Append("-- os módulos de scripts/ (o Studio junta no começo; o require devolve o que cada um devolve)\n");
        sb.Append("local __modulos, __prontos = {}, {}\n");
        sb.Append("function require(nome)\n  local r = __prontos[nome]\n  if r == nil then\n    local f = __modulos[nome]\n");
        sb.Append("    if not f then error(\"o modulo \" .. tostring(nome) .. \" nao esta em scripts/\", 2) end\n");
        sb.Append("    r = f(nome)\n    if r == nil then r = true end\n    __prontos[nome] = r\n  end\n  return r\nend\n");
        foreach (string m in mods)
        {
            string texto = File.ReadAllText(m).TrimStart('\uFEFF').Replace("\r\n", "\n");
            sb.Append(CultureInfo.InvariantCulture, $"__modulos[\"{Path.GetFileNameWithoutExtension(m)}\"] = function(...)\n");
            sb.Append(texto);
            if (!texto.EndsWith('\n')) sb.Append('\n');
            sb.Append("end\n");
        }
        return sb.ToString();
    }

    // ------------------------------------------------------------------ o vídeo de intro

    /// <summary>O formato da intro no jogo: Theora (.ogv, decodificado no EE) ou MPEG-2 (.m2v, no IPU).</summary>
    public enum Ps2FormatoVideo { Theora = 0, Mpeg = 1 }

    /// <summary>A intro no build/ do projeto e no disco (VIDEO/INTRO.OGV ou VIDEO/INTRO.M2V).</summary>
    public static string ArquivoIntro(Ps2FormatoVideo f) => f == Ps2FormatoVideo.Mpeg ? "INTRO.M2V" : "INTRO.OGV";

    /// <summary>O som da intro MPEG no build/ e no disco (VIDEO/INTRO.OGG, Ogg Vorbis: o .m2v não tem som; no Theora o
    /// som vai dentro do .ogv).</summary>
    public const string ArquivoSomIntro = "INTRO.OGG";
    /// <summary>O maior vídeo que vai dentro do ELF (no disco não há limite prático).</summary>
    public const int IntroMaxEmbutida = 16 * 1024 * 1024;
    /// <summary>Extensões de arquivo de vídeo suportadas pela engine.</summary>
    public static readonly string[] ExtensoesVideo = [".ogv", ".m2v", ".mp4", ".mkv", ".mov", ".avi", ".webm", ".mpg", ".mpeg", ".m4v"];
    private static readonly string[] ExtVideo = ExtensoesVideo;

    /// <summary>O <c>assets/video/intro.*</c> do projeto, se houver.</summary>
    public static string? FonteIntro(string projectDir)
    {
        string pasta = Path.Combine(projectDir, "assets", "video");
        if (!Directory.Exists(pasta)) return null;
        foreach (string ext in ExtVideo)
        {
            string f = Path.Combine(pasta, "intro" + ext);
            if (File.Exists(f)) return f;
        }
        return null;
    }

    /// <summary>
    /// O formato que o projeto quer: "video" no ps2projeto.json ("mpeg", o padrão: o IPU decodifica e o EE fica livre;
    /// ou "theora"). Os dois tocam em todos os desenhos (no "ps2gl" o quadro do MPEG vira uma textura do ps2gl).
    /// </summary>
    public static Ps2FormatoVideo FormatoVideo(string projectDir)
    {
        Ps2ProjetoInfo info = Info(projectDir) ?? new Ps2ProjetoInfo();
        return string.Equals(info.Video, "theora", StringComparison.OrdinalIgnoreCase) ? Ps2FormatoVideo.Theora : Ps2FormatoVideo.Mpeg;
    }

    /// <summary>É um Ogg com um fluxo Theora (a 1ª página com o cabeçalho "\x80theora")?</summary>
    public static bool EhOgvTheora(byte[] d)
    {
        if (d.Length < 64 || d[0] != (byte)'O' || d[1] != (byte)'g' || d[2] != (byte)'g' || d[3] != (byte)'S') return false;
        ReadOnlySpan<byte> theora = [0x80, (byte)'t', (byte)'h', (byte)'e', (byte)'o', (byte)'r', (byte)'a'];
        int fim = Math.Min(d.Length, 64 * 1024);
        return d.AsSpan(0, fim).IndexOf(theora) >= 0;
    }

    /// <summary>É um fluxo de vídeo MPEG elementar (começa no cabeçalho de sequência 00 00 01 B3)?</summary>
    public static bool EhM2v(byte[] d) => d.Length >= 12 && d[0] == 0 && d[1] == 0 && d[2] == 1 && d[3] == 0xB3;

    /// <summary>É um Ogg com um fluxo Vorbis (o cabeçalho "\x01vorbis" no começo)?</summary>
    public static bool EhOggVorbis(byte[] d)
    {
        if (d.Length < 64 || d[0] != (byte)'O' || d[1] != (byte)'g' || d[2] != (byte)'g' || d[3] != (byte)'S') return false;
        ReadOnlySpan<byte> vorbis = [0x01, (byte)'v', (byte)'o', (byte)'r', (byte)'b', (byte)'i', (byte)'s'];
        return d.AsSpan(0, Math.Min(d.Length, 64 * 1024)).IndexOf(vorbis) >= 0;
    }

    /// <summary>A intro pronta: o vídeo, o formato e o som (Ogg Vorbis à parte, só no MPEG; nulo = mudo ou Theora, que
    /// leva o som dentro do .ogv).</summary>
    public sealed record Ps2Intro(byte[] Dados, Ps2FormatoVideo Formato, byte[]? Som);

    /// <summary>
    /// A intro pronta para o PS2, com o som:
    /// <list type="bullet">
    /// <item>um <c>.ogv</c> (Theora, com ou sem som Vorbis dentro) ou um <c>.m2v</c> (MPEG elementar) vai como está,
    /// conferido; o som de um <c>.m2v</c> pronto é um <c>intro.ogg</c> (Vorbis) ao lado dele, se houver;</item>
    /// <item>os outros formatos são convertidos pelo FFmpeg do projeto (tools/ffmpeg, LGPL) para o formato do projeto:
    /// Theora em no máximo 320x240 (o EE decodifica ~37 quadros por segundo de 320x240) ou MPEG-2 em no máximo
    /// 640x448 com lados múltiplos de 16 (o IPU; a conversão de cor vai em pedaços de 1023 macroblocos), sempre a 30
    /// quadros por segundo e mantendo a proporção. O MPEG repete o último quadro (o libmpeg não entrega o último).
    /// O som vira Vorbis de 24000 Hz, estéreo (o mesmo formato do fluxo da música): dentro do .ogv, ou num .ogg à
    /// parte para o MPEG. Um vídeo sem som fica mudo.</item>
    /// </list>
    /// A conversão fica em <c>cache/ps2_intro_*</c> (pelo conteúdo do arquivo de origem e pelo formato). Nulo se o
    /// projeto não tem intro ou se deu erro (o erro vai para problemas).
    /// </summary>
    /// <summary>
    /// O vídeo da Vektor Studios que vai no disco deste projeto: o mestre 16:9 do PS2 (<see cref="MarcaEngine.ArquivoPs2"/>),
    /// ou null com o "semMarcaEngine" do ps2projeto.json ou fora do repositório.
    /// </summary>
    public static string? MarcaDoDisco(string projectDir) => Info(projectDir)?.SemMarcaEngine == true ? null : MarcaEngine.ArquivoPs2(projectDir);

    public static Ps2Intro? IntroVideo(string projectDir, List<string> problemas, bool disco = false)
    {
        string? fonte = FonteIntro(projectDir);
        // 07/11/2026: no disco, o vídeo da Vektor Studios vem por último, emendado depois da intro do jogo (Start pula o
        // fluxo inteiro e vai ao título). Fora do disco a intro fica dentro do ELF, na RAM o jogo todo: lá ele não entra.
        // Uma intro pronta (.ogv ou .m2v) vai como está: não há como emendar sem converter de novo.
        bool comMarca = false; // o vídeo inteiro fica na RAM até tocar: com o da engine, o MPEG vai mais leve
        // DT-451 (03/12/2026): o jogo 2D toca só o vídeo da engine, em Theora dentro do ELF (dentro e fora do disco)
        if (Eh2d(projectDir))
        {
            return MarcaDoDisco(projectDir) is { } marca2d
                ? ConverterVideo(projectDir, marca2d, Ps2FormatoVideo.Theora, problemas, "ps2_intro_", "o vídeo da engine", true)
                : null;
        }
        if (disco && MarcaDoDisco(projectDir) is { } marca && !(fonte?.EndsWith(".ogv", StringComparison.OrdinalIgnoreCase) == true || fonte?.EndsWith(".m2v", StringComparison.OrdinalIgnoreCase) == true))
        {
            comMarca = true;
            fonte = fonte == null ? marca : EmendarMarca(projectDir, fonte, marca, problemas);
            if (fonte == null) return null;
        }
        if (fonte == null) return null;
        return ConverterVideo(projectDir, fonte, FormatoVideo(projectDir), problemas, "ps2_intro_", "a intro", comMarca);
    }

    /// <summary>
    /// Converte um vídeo para o formato do PS2 (Theora em .ogv ou MPEG-2 em .m2v com som em .ogg à parte).
    /// Reaproveitado pela intro e pelos vídeos de assets/videos/.
    /// </summary>
    public static Ps2Intro? ConverterVideo(string projectDir, string fonte, Ps2FormatoVideo formato, List<string> problemas, string prefixoCache = "ps2_intro_", string contexto = "a intro", bool comMarca = false)
    {
        byte[] origem = File.ReadAllBytes(fonte);
        if (fonte.EndsWith(".ogv", StringComparison.OrdinalIgnoreCase))
        {
            if (EhOgvTheora(origem)) return new Ps2Intro(origem, Ps2FormatoVideo.Theora, null);
            problemas.Add($"{Path.GetFileName(fonte)} não é um vídeo Theora (Ogg): converta de novo ou troque por um .mp4.");
            return null;
        }
        if (fonte.EndsWith(".m2v", StringComparison.OrdinalIgnoreCase))
        {
            if (!EhM2v(origem))
            {
                problemas.Add($"{Path.GetFileName(fonte)} não é um fluxo de vídeo MPEG (.m2v elementar): troque por um .mp4.");
                return null;
            }
            string ogg = Path.ChangeExtension(fonte, ".ogg");
            byte[]? som = File.Exists(ogg) ? File.ReadAllBytes(ogg) : null;
            if (som != null && !EhOggVorbis(som))
            {
                string quem = contexto == "a intro" ? "a intro" : "o vídeo";
                problemas.Add($"{Path.GetFileName(ogg)} não é um som Ogg Vorbis: {quem} fica muda.");
                som = null;
            }
            return new Ps2Intro(origem, Ps2FormatoVideo.Mpeg, som);
        }
        string ext = formato == Ps2FormatoVideo.Mpeg ? ".m2v" : ".ogv";
        // "s2": a conversão com som e o MPEG até 640x448 (as conversões antigas, mudas, não servem mais)
        string chave = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(origem))[..16] + (comMarca ? "s2m" : "s2");
        string cache = Path.Combine(projectDir, "cache", $"{prefixoCache}{chave}{ext}");
        string cacheSom = Path.Combine(projectDir, "cache", $"{prefixoCache}{chave}.ogg");
        string cacheMudo = cacheSom + ".mudo";
        byte[]? SomDoCache() => formato == Ps2FormatoVideo.Mpeg && File.Exists(cacheSom) ? File.ReadAllBytes(cacheSom) : null;
        if (File.Exists(cache) && (formato != Ps2FormatoVideo.Mpeg || File.Exists(cacheSom) || File.Exists(cacheMudo)))
            return new Ps2Intro(File.ReadAllBytes(cache), formato, SomDoCache());
        string? ffmpeg = Video.Editing.Ffmpeg.Find(projectDir);
        if (ffmpeg == null)
        {
            problemas.Add(contexto == "a intro"
                ? "Falta o FFmpeg (tools/ffmpeg) para converter a intro; ou ponha um intro.ogv ou intro.m2v pronto."
                : $"Falta o FFmpeg (tools/ffmpeg) para converter {Path.GetFileName(fonte)}; ou ponha um .ogv ou .m2v pronto.");
            return null;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(cache)!);
        string tmp = cache + ".tmp" + ext;
        string[] somVorbis = ["-c:a", "libvorbis", "-ar", "24000", "-ac", "2", "-q:a", "3"];
        string[] args = formato == Ps2FormatoVideo.Mpeg
            ? ["-y", "-v", "error", "-i", fonte, "-an",
               "-vf", "scale=w=640:h=448:force_original_aspect_ratio=decrease,scale=trunc(iw/16)*16:trunc(ih/16)*16,fps=30,tpad=stop_mode=clone:stop=1",
               "-c:v", "mpeg2video", "-q:v", comMarca ? "7" : "3", "-g", "15", "-bf", "0", "-f", "mpeg2video", tmp]
            : ["-y", "-v", "error", "-i", fonte,
               "-vf", "scale=w=320:h=240:force_original_aspect_ratio=decrease,scale=trunc(iw/2)*2:trunc(ih/2)*2,fps=30",
               "-c:v", "libtheora", "-q:v", "7", .. somVorbis, tmp];
        string? erro = Video.Editing.Ffmpeg.Run(ffmpeg, args);
        if (erro != null || !File.Exists(tmp))
        {
            problemas.Add($"O FFmpeg não converteu {Path.GetFileName(fonte)}: {erro}");
            return null;
        }
        if (formato == Ps2FormatoVideo.Mpeg)
        {
            // o som à parte (o .m2v não tem som); sem faixa de som no original, a intro fica muda
            string tmpSom = cacheSom + ".tmp.ogg";
            string? erroSom = Video.Editing.Ffmpeg.Run(ffmpeg, ["-y", "-v", "error", "-i", fonte, "-vn", .. somVorbis, tmpSom]);
            if (erroSom == null && File.Exists(tmpSom) && new FileInfo(tmpSom).Length > 0) File.Move(tmpSom, cacheSom, overwrite: true);
            else
            {
                if (File.Exists(tmpSom)) File.Delete(tmpSom);
                File.WriteAllText(cacheMudo, "o vídeo de origem não tem som\n");
            }
        }
        File.Move(tmp, cache, overwrite: true);
        return new Ps2Intro(File.ReadAllBytes(cache), formato, SomDoCache());
    }

    /// <summary>A intro do jogo seguida do vídeo da engine, num arquivo só em cache/ (nulo se o FFmpeg falhar; o erro vai para problemas).</summary>
    private static string? EmendarMarca(string projectDir, string intro, string marca, List<string> problemas)
    {
        byte[] h = System.Security.Cryptography.SHA256.HashData([.. File.ReadAllBytes(intro), .. File.ReadAllBytes(marca)]);
        string saida = Path.Combine(projectDir, "cache", $"ps2_intro_marca_{Convert.ToHexString(h)[..16]}.mkv");
        if (File.Exists(saida)) return saida;
        string? ffmpeg = Video.Editing.Ffmpeg.Find(projectDir);
        if (ffmpeg == null)
        {
            problemas.Add("Falta o FFmpeg (tools/ffmpeg) para emendar o vídeo da engine na intro.");
            return null;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(saida)!);
        const string quadro = "scale=960:720:force_original_aspect_ratio=decrease,pad=960:720:(ow-iw)/2:(oh-ih)/2,fps=30,format=yuv420p,setsar=1";
        string tmp = saida + ".tmp.mkv";
        string[] entrada = ["-y", "-v", "error", "-i", intro, "-i", marca];
        string[] video = ["-c:v", "mpeg4", "-q:v", "2", tmp];
        string? erro = Video.Editing.Ffmpeg.Run(ffmpeg, [.. entrada, "-filter_complex",
            $"[0:v]{quadro}[a];[1:v]{quadro}[b];[0:a]aresample=48000,aformat=channel_layouts=stereo[sa];[1:a]aresample=48000,aformat=channel_layouts=stereo[sb];[a][sa][b][sb]concat=n=2:v=1:a=1[v][s]",
            "-map", "[v]", "-map", "[s]", "-c:a", "libvorbis", "-q:a", "6", .. video]);
        // a intro do jogo pode não ter faixa de som: aí a emenda sai sem o som
        if (erro != null) erro = Video.Editing.Ffmpeg.Run(ffmpeg, [.. entrada, "-filter_complex", $"[0:v]{quadro}[a];[1:v]{quadro}[b];[a][b]concat=n=2:v=1:a=0[v]", "-map", "[v]", .. video]);
        if (erro != null || !File.Exists(tmp))
        {
            problemas.Add($"O FFmpeg não emendou o vídeo da engine na intro: {erro}");
            return null;
        }
        File.Move(tmp, saida, overwrite: true);
        return saida;
    }

    /// <summary>
    /// Gera <c>src/video_intro.c</c>: a intro dentro do ELF (build normal) ou vazia (build do disco, que lê
    /// VIDEO/INTRO.*, ou sem intro), com o formato. Devolve o tamanho da intro (0 = não tem).
    /// </summary>
    /// <summary>O projeto é do modelo 2D (o tela2d.h da engine 2D em src/).</summary>
    public static bool Eh2d(string projectDir) => File.Exists(Path.Combine(projectDir, "src", "tela2d.h"));

    public static int GerarVideos(string projectDir, bool disco, List<string> problemas)
    {
        Ps2Intro? intro = IntroVideo(projectDir, problemas, disco);
        if (Eh2d(projectDir)) disco = false; // o 2D não lê o disco: o vídeo vai sempre dentro do ELF
        int total = intro == null ? 0 : intro.Dados.Length + (intro.Som?.Length ?? 0);
        if (intro != null && !disco && total > IntroMaxEmbutida)
        {
            problemas.Add($"A intro tem {total / 1024} KB com o som; dentro do ELF cabem {IntroMaxEmbutida / 1024 / 1024} MB: use o disco (ps1cli ps2 iso) ou um vídeo menor.");
            intro = null;
        }
        byte[] embutir = disco || intro == null ? [] : intro.Dados;
        byte[] somEmbutir = disco || intro?.Som == null ? [] : intro.Som;
        int formato = embutir.Length > 0 ? (int)intro!.Formato : 0;
        var sb = new StringBuilder();
        sb.Append("/* AUTO-GERADO pelo PS1 Engine Studio (Ps2Projeto.GerarVideos): a intro do projeto (assets/video/intro.*). Não edite. */\n");
        sb.Append("#include \"tela_video.h\"\n\n");
        sb.Append(CultureInfo.InvariantCulture, $"const unsigned char g_VideoIntro[{Math.Max(1, embutir.Length)}] __attribute__((aligned(64))) = {{");
        sb.Append(embutir.Length == 0 ? "0" : string.Join(",", embutir.Select(b => b.ToString(CultureInfo.InvariantCulture))));
        sb.Append(CultureInfo.InvariantCulture, $"}};\nconst int g_VideoIntroTamanho = {embutir.Length};\nconst int g_VideoIntroFormato = {formato};\n");
        sb.Append(CultureInfo.InvariantCulture, $"const unsigned char g_VideoIntroSom[{Math.Max(1, somEmbutir.Length)}] __attribute__((aligned(64))) = {{");
        sb.Append(somEmbutir.Length == 0 ? "0" : string.Join(",", somEmbutir.Select(b => b.ToString(CultureInfo.InvariantCulture))));
        sb.Append(CultureInfo.InvariantCulture, $"}};\nconst int g_VideoIntroSomTamanho = {somEmbutir.Length};\n");
        Directory.CreateDirectory(Path.Combine(projectDir, "src"));
        File.WriteAllText(Path.Combine(projectDir, "src", "video_intro.c"), sb.ToString());
        return intro?.Dados.Length ?? 0;
    }

    // ------------------------------------------------------------------ o pacote de assets do disco

    /// <summary>O arquivo do pacote dentro do projeto (build/) e no disco (ASSETS/).</summary>
    public const string ArquivoPacote = "PACOTE.BIN";

    /// <summary>FNV-1a de 32 bits (a soma de conferência do pacote; o pacote.c do jogo faz a mesma conta).</summary>
    public static uint Fnv1a(ReadOnlySpan<byte> d)
    {
        uint h = 2166136261u;
        foreach (byte b in d)
        {
            h ^= b;
            h *= 16777619u;
        }
        return h;
    }

    /// <summary>Os vértices por lote da entrada da VU1 sem luz (o VU1_LOTE_COR e o VU1_LOTE_TEX do vu1.h).</summary>
    public const int LoteVu1Cor = 108, LoteVu1Tex = 72;

    /// <summary>
    /// O bloco dos lotes prontos da VU1 de um objeto parado (item 8): o cabeçalho ("LOTE", lotes, qwords dos dados, o
    /// prefixo), a tabela (vértices, início em qwords, qwords, 0 por lote) e os dados. Cada lote tem, para cada região de
    /// entrada (as posições no espaço do modelo, x, y, z, 1; as cores em inteiros, R, G, B vezes 128 e 0x80, como o
    /// CoresInteiras da engine; e o S, T, 0, 1 com textura), 1 qword de códigos da VIF (NOP, NOP, STCYCL 1/1 e o UNPACK V4-32
    /// de k qwords no buffer da vez, o bit TOPS ligado, no endereço 8 + prefixo + região x k: o mesmo que o Vu1_Objeto monta) e
    /// os k qwords. A engine põe o cabeçalho do lote (a matriz do pedaço vezes a da câmera, o prefixo e a GIFTAG), uma
    /// referência a estes dados e o MSCAL.
    /// </summary>
    public static byte[] LotesVu1(Ps2Malha m, bool comTextura)
    {
        int lote = comTextura ? LoteVu1Tex : LoteVu1Cor, p = comTextura ? 2 : 0, regioes = comTextura ? 3 : 2, n = m.Pos.Count;
        var lotes = new List<(int K, int Ini, int Qw)>();
        int ini = 0;
        for (int i = 0; i + 3 <= n; i += lote)
        {
            int k = Math.Min(lote, (n - i) / 3 * 3);
            lotes.Add((k, ini, regioes * (k + 1)));
            ini += regioes * (k + 1);
        }
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write("LOTE"u8.ToArray());
        w.Write(lotes.Count);
        w.Write(ini);
        w.Write(p);
        foreach (var (k, i0, qw) in lotes)
        {
            w.Write(k);
            w.Write(i0);
            w.Write(qw);
            w.Write(0);
        }
        int v0 = 0;
        foreach (var (k, _, _) in lotes)
        {
            for (int r = 0; r < regioes; r++)
            {
                w.Write(0u);
                w.Write(0u);
                w.Write(0x01000101u); // STCYCL CL = 1, WL = 1
                w.Write(0x6C000000u | ((uint)(k & 0xFF) << 16) | 0x8000u | (uint)(8 + p + r * k)); // UNPACK V4-32, TOPS
                for (int v = v0; v < v0 + k; v++)
                {
                    if (r == 0)
                    {
                        w.Write(m.Pos[v].X);
                        w.Write(m.Pos[v].Y);
                        w.Write(m.Pos[v].Z);
                        w.Write(1f);
                    }
                    else if (r == 1)
                    {
                        // o (u32)(c * 128) da engine: trunca, sem arredondar
                        w.Write((uint)(m.Cor[v].X * 128f));
                        w.Write((uint)(m.Cor[v].Y * 128f));
                        w.Write((uint)(m.Cor[v].Z * 128f));
                        w.Write(0x80u);
                    }
                    else
                    {
                        w.Write(m.St![v].X);
                        w.Write(m.St[v].Y);
                        w.Write(0f);
                        w.Write(1f);
                    }
                }
            }
            v0 += k;
        }
        w.Flush();
        return ms.ToArray();
    }

    /// <summary>A base que o STROW soma ao inteiro de 16 bits da posição (0x4B000000 = 2^23: o float de 2^23 + n é exato).</summary>
    public const float BaseLoteCompacto = 8388608f;

    /// <summary>
    /// Os lotes prontos no formato menor (HE2 etapa 2a, 22/11): 20 bytes por vértice em vez de 48 (16 com textura: 12). O
    /// cabeçalho é "LOTC", lotes, qwords, o prefixo; 2 qwords (o passo e o mínimo de x, y, z da quantização, em float); a
    /// tabela como no "LOTE". Cada lote, para a VIF1: STROW (2^23 em x, y, z e 1,0 em w), STMOD 1 (a soma), STCYCL 1/1, o
    /// UNPACK V4-16 sem sinal das posições (o inteiro de 16 bits mais o STROW vira o float 2^23 + n, e o w = 0 vira 1,0);
    /// STMOD 0; o UNPACK V4-8 sem sinal das cores (R, G, B vezes 128 e 0x80, como o CoresInteiras da engine); com textura, o
    /// UNPACK V2-32 do S, T; NOPs até fechar o qword. A VU1 não muda: a engine põe a volta da quantização (posição = passo *
    /// (2^23 + n) + mínimo - passo * 2^23) na matriz do pedaço. Devolve null quando uma cor passa de 255 (vai o "LOTE").
    /// </summary>
    public static byte[]? LotesVu1Compacto(Ps2Malha m, bool comTextura)
    {
        int n = m.Pos.Count;
        if (n < 3) return null;
        var cores = new uint[n * 3];
        for (int v = 0; v < n; v++)
        {
            Vector3 c = m.Cor[v];
            float[] cc = [c.X, c.Y, c.Z];
            for (int e = 0; e < 3; e++)
            {
                uint u = (uint)(cc[e] * 128f); // o (u32)(c * 128) da engine
                if (cc[e] < 0f || u > 255) return null;
                cores[v * 3 + e] = u;
            }
        }
        var min = new float[3];
        var passo = new float[3];
        for (int e = 0; e < 3; e++)
        {
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (Vector3 p in m.Pos)
            {
                float x = e == 0 ? p.X : (e == 1 ? p.Y : p.Z);
                lo = Math.Min(lo, x);
                hi = Math.Max(hi, x);
            }
            min[e] = lo;
            // nunca grande num eixo sem largura: o float de passo * 2^23 perde o que passa de um passo
            passo[e] = Math.Max((hi - lo) / 65535f, 1e-6f);
        }
        int lote = comTextura ? LoteVu1Tex : LoteVu1Cor, p0 = comTextura ? 2 : 0;
        var lotes = new List<(int K, int Ini, int Qw)>();
        int ini = 0;
        for (int i = 0; i + 3 <= n; i += lote)
        {
            int k = Math.Min(lote, (n - i) / 3 * 3), palavras = 10 + 3 * k + (comTextura ? 1 + 2 * k : 0), qw = (palavras + 3) / 4;
            lotes.Add((k, ini, qw));
            ini += qw;
        }
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write("LOTC"u8.ToArray());
        w.Write(lotes.Count);
        w.Write(ini);
        w.Write(p0);
        for (int e = 0; e < 3; e++) w.Write(passo[e]);
        w.Write(0f);
        for (int e = 0; e < 3; e++) w.Write(min[e]);
        w.Write(0f);
        foreach (var (k, i0, qw) in lotes)
        {
            w.Write(k);
            w.Write(i0);
            w.Write(qw);
            w.Write(0);
        }
        int v0 = 0;
        foreach (var (k, _, qw) in lotes)
        {
            long comeco = ms.Position;
            w.Write(0x30000000u); // STROW
            w.Write(0x4B000000u);
            w.Write(0x4B000000u);
            w.Write(0x4B000000u);
            w.Write(0x3F800000u);
            w.Write(0x05000001u); // STMOD 1 (soma o STROW)
            w.Write(0x01000101u); // STCYCL CL = 1, WL = 1
            w.Write(0x6D000000u | ((uint)(k & 0xFF) << 16) | 0xC000u | (uint)(8 + p0)); // UNPACK V4-16, sem sinal, TOPS
            for (int v = v0; v < v0 + k; v++)
            {
                Vector3 p = m.Pos[v];
                float[] pp = [p.X, p.Y, p.Z];
                for (int e = 0; e < 3; e++) w.Write((ushort)Math.Clamp((int)MathF.Round((pp[e] - min[e]) / passo[e]), 0, 65535));
                w.Write((ushort)0);
            }
            w.Write(0x05000000u); // STMOD 0
            w.Write(0x6E000000u | ((uint)(k & 0xFF) << 16) | 0xC000u | (uint)(8 + p0 + k)); // UNPACK V4-8, sem sinal, TOPS
            for (int v = v0; v < v0 + k; v++)
            {
                w.Write((byte)cores[v * 3]);
                w.Write((byte)cores[v * 3 + 1]);
                w.Write((byte)cores[v * 3 + 2]);
                w.Write((byte)0x80);
            }
            if (comTextura)
            {
                w.Write(0x64000000u | ((uint)(k & 0xFF) << 16) | 0x8000u | (uint)(8 + p0 + 2 * k)); // UNPACK V2-32, TOPS
                for (int v = v0; v < v0 + k; v++)
                {
                    w.Write(m.St![v].X);
                    w.Write(m.St[v].Y);
                }
            }
            while (ms.Position - comeco < qw * 16) w.Write(0u);
            v0 += k;
        }
        w.Flush();
        return ms.ToArray();
    }

    /// <summary>O bloco dos lotes prontos que vai no pacote: o formato menor e, se a cor não couber nele, o de antes.</summary>
    public static byte[] LotesDoPacote(Ps2Malha m, bool comTextura) => LotesVu1Compacto(m, comTextura) ?? LotesVu1(m, comTextura);

    /// <summary>A versão do <c>PACOTE.BIN</c> que o Studio grava (o pacote.c lê a 1 e a 2).</summary>
    public const int VersaoPacote = 2;

    /// <summary>O alinhamento de cada entrada do pacote (um setor do CD/DVD: o jogo lê cada entrada sozinha).</summary>
    public const int SetorPacote = 2048;

    /// <summary>O nome de uma entrada no diretório do pacote (o FNV-1a dele é a chave).</summary>
    public static string ChavePacote(int tipo, string nome) => (tipo == 1 ? "modelo/" : "som/") + nome;

    /// <summary>
    /// Grava <c>build/PACOTE.BIN</c> (versão 2): os objetos e os sons da Produção IA para o jogo carregar do disco (o mesmo
    /// conteúdo do <c>modelos_ia.c</c> e do <c>sons_ia.c</c>, sem compilar dentro do ELF). Formato (little-endian; o
    /// pacote.c lê):
    /// <list type="bullet">
    /// <item>cabeçalho de 64 bytes: "PS2P", versão 2, entradas, tamanho do arquivo, FNV-1a do diretório, objetos, sons, e 0
    /// até o fim;</item>
    /// <item>o diretório (em 64, em ordem crescente de chave): 32 bytes por entrada: a chave (FNV-1a de "modelo/nome" ou
    /// "som/nome"), o tipo (1 objeto, 2 som), onde começa (múltiplo de 2048: um setor), os bytes no disco, os bytes
    /// descomprimidos, a compressão (0 nenhuma, 1 LZ4 em bloco: <see cref="Ps2Lz4"/>, só quando diminui 10%), o FNV-1a dos
    /// bytes descomprimidos e a ordem dentro do tipo;</item>
    /// <item>cada entrada começa num setor (2048) e, descomprimida, é como na versão 1: o objeto com nome (32 bytes), vértices,
    /// lado da textura, bits (4 ou 8) e as marcas (bit 0: a textura vem arrumada para o GS, <see cref="Ps2GsArranjo"/>, nas
    /// de lado 128 ou 256, fora do desenho "ps2gl"; bit 1: os lotes prontos; bit 2, F24: os mipmaps, a textura em linhas); posições e cores (3 floats por vértice), o S/T, os índices e a paleta,
    /// cada bloco completado até 16 bytes; o som com nome (32), tamanho, taxa, amostras, completado até 64, e os dados do
    /// audsrv.</item>
    /// </list>
    /// Os "lotes da VU1 prontos" (item 8; a decisão do usuário: só para objetos parados) vão só nos objetos com
    /// <c>"lotePronto": true</c> no objeto.json (sem a luz do jogo e sem LOD; a engine monta os outros ao carregar): a marca 2
    /// e, depois da paleta (ou das cores, sem textura), alinhado a 16: "LOTE", lotes, qwords dos dados, o prefixo (2 com
    /// textura: o TEX0; 0 sem); uma linha de 16 bytes por lote (vértices, onde começa em qwords, qwords, 0); e os dados de
    /// cada lote como a VIF1 lê (<see cref="LotesVu1"/>); desde o HE2 (22/11), no formato menor "LOTC"
    /// (<see cref="LotesVu1Compacto"/>) quando as cores cabem nele.
    /// </summary>
    public static (int Modelos, int Sons, int Bytes) GerarPacote(string projectDir, List<string> problemas)
    {
        List<Ps2ModeloColetado> modelos = ColetarModelos(projectDir, problemas);
        List<Ps2SomColetado> sons = ColetarSons(projectDir, problemas);
        var entradas = new List<(uint Chave, int Tipo, int Ordem, byte[] Dados)>();
        // o ps2gl converte as texturas para RGBA pela ordem normal dos índices: nele, nada vai arrumado
        bool podeArrumar = !string.Equals((Info(projectDir)?.Desenho ?? "vu1").Trim(), "ps2gl", StringComparison.OrdinalIgnoreCase);
        static void Nome(BinaryWriter w, string n)
        {
            var b = new byte[32];
            string c = CString(n);
            Encoding.ASCII.GetBytes(c[..Math.Min(31, c.Length)]).CopyTo(b, 0);
            w.Write(b);
        }
        static void Alinhar(MemoryStream ms, BinaryWriter w, int a)
        {
            while (ms.Position % a != 0) w.Write((byte)0);
        }
        for (int i = 0; i < modelos.Count; i++)
        {
            Ps2ModeloColetado c = modelos[i];
            using var ms = new MemoryStream();
            using var w = new BinaryWriter(ms);
            Nome(w, c.Nome);
            Ps2Malha m = c.Malha;
            Ps2Textura? tx = c.Textura is { } t0 && m.St != null ? t0 : null;
            int lado = tx?.Lado ?? 0;
            // F24: com os mipmaps a textura vai em linhas (a engine tira os níveis dos índices), sem o arranjo do GS
            bool mip = c.Mipmap && tx != null;
            bool arrumada = podeArrumar && tx != null && !mip && Ps2GsArranjo.Cabe(lado, tx.Bits);
            w.Write(m.Pos.Count);
            w.Write(lado);
            w.Write(tx?.Bits ?? 0);
            w.Write((arrumada ? 1 : 0) | (c.LotePronto ? 2 : 0) | (mip ? 4 : 0));
            foreach (Vector3 q in m.Pos)
            {
                w.Write(q.X);
                w.Write(q.Y);
                w.Write(q.Z);
            }
            foreach (Vector3 k in m.Cor)
            {
                w.Write(k.X);
                w.Write(k.Y);
                w.Write(k.Z);
            }
            Alinhar(ms, w, 16);
            if (tx != null)
            {
                foreach (Vector2 s in m.St!)
                {
                    w.Write(s.X);
                    w.Write(s.Y);
                }
                Alinhar(ms, w, 16);
                if (arrumada)
                {
                    var idx = new byte[lado * lado];
                    for (int y = 0; y < lado; y++)
                        for (int x = 0; x < lado; x++)
                            idx[y * lado + x] = (byte)tx.Indice(x, y);
                    w.Write(tx.Bits == 4 ? Ps2GsArranjo.Arrumar4(idx, lado, lado) : Ps2GsArranjo.Arrumar8(idx, lado, lado));
                }
                else w.Write(tx.Indices);
                Alinhar(ms, w, 16);
                foreach (uint k in tx.Clut) w.Write(k);
            }
            Alinhar(ms, w, 16);
            if (c.LotePronto) w.Write(LotesDoPacote(m, tx != null));
            w.Flush();
            entradas.Add((Fnv1a(Encoding.ASCII.GetBytes(ChavePacote(1, c.Nome))), 1, i, ms.ToArray()));
        }
        for (int i = 0; i < sons.Count; i++)
        {
            Ps2SomColetado s = sons[i];
            using var ms = new MemoryStream();
            using var w = new BinaryWriter(ms);
            Nome(w, s.Nome);
            w.Write(s.Apcm.Length);
            w.Write(s.Taxa);
            w.Write(s.Amostras);
            w.Write(0);
            Alinhar(ms, w, 64);
            w.Write(s.Apcm);
            Alinhar(ms, w, 64);
            w.Flush();
            entradas.Add((Fnv1a(Encoding.ASCII.GetBytes(ChavePacote(2, s.Nome))), 2, i, ms.ToArray()));
        }
        // o personagem do jogador (tipo 3, um só): no disco ele sai do ELF (o personagem_ia.c fica vazio)
        int personagens = 0;
        string? fontePers = File.Exists(Path.Combine(projectDir, "src", "persia_carga.c")) ? Ps2Personagem.Fonte(projectDir) : null;
        Ps2PersonagemDados? pers = fontePers != null ? Ps2Personagem.LerJogador(projectDir, fontePers, problemas) : null;
        if (pers != null)
        {
            entradas.Add((Fnv1a(Encoding.ASCII.GetBytes("personagem/jogador")), 3, 0, Ps2Personagem.Bloco(pers)));
            personagens = 1;
        }
        // o diretório em ordem de chave (o jogo acha uma entrada por busca binária)
        entradas.Sort((a, b) => a.Chave != b.Chave ? a.Chave.CompareTo(b.Chave) : a.Tipo != b.Tipo ? a.Tipo.CompareTo(b.Tipo) : a.Ordem.CompareTo(b.Ordem));
        int dirFim = 64 + 32 * entradas.Count;
        int pos = (dirFim + SetorPacote - 1) / SetorPacote * SetorPacote;
        var dir = new byte[32 * entradas.Count];
        var corpo = new List<(int Pos, byte[] Bytes)>();
        for (int k = 0; k < entradas.Count; k++)
        {
            var e = entradas[k];
            byte[] lz = Ps2Lz4.Comprimir(e.Dados);
            bool comp = lz.Length * 10 < e.Dados.Length * 9;
            byte[] disco = comp ? lz : e.Dados;
            Span<byte> d = dir.AsSpan(32 * k, 32);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(d, e.Chave);
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(d[4..], e.Tipo);
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(d[8..], pos);
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(d[12..], disco.Length);
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(d[16..], e.Dados.Length);
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(d[20..], comp ? 1 : 0);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(d[24..], Fnv1a(e.Dados));
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(d[28..], e.Ordem);
            corpo.Add((pos, disco));
            pos = (pos + disco.Length + SetorPacote - 1) / SetorPacote * SetorPacote;
        }
        var arq = new byte[Math.Max(pos, (dirFim + SetorPacote - 1) / SetorPacote * SetorPacote)];
        "PS2P"u8.CopyTo(arq);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(arq.AsSpan(4), VersaoPacote);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(arq.AsSpan(8), entradas.Count);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(arq.AsSpan(12), arq.Length);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(arq.AsSpan(16), Fnv1a(dir));
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(arq.AsSpan(20), modelos.Count);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(arq.AsSpan(24), sons.Count);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(arq.AsSpan(28), personagens);
        dir.CopyTo(arq.AsSpan(64));
        foreach (var (p0, bytes) in corpo) bytes.CopyTo(arq.AsSpan(p0));
        string caminho = Path.Combine(projectDir, "build", ArquivoPacote);
        Directory.CreateDirectory(Path.GetDirectoryName(caminho)!);
        File.WriteAllBytes(caminho, arq);
        return (modelos.Count, sons.Count, arq.Length);
    }

    // ------------------------------------------------------------------ fonte do texto -> C

    /// <summary>O texto do TEXTOTEST (as letras, os números e um acento).</summary>
    public const string TextoTeste = "Teste PS2 123 ação";

    /// <summary>
    /// Gera <c>src/fonte_ps2.c</c>: a fonte do projeto (<see cref="Ps2ProjetoInfo.Fonte"/>, no tamanho dele) pelo mesmo
    /// <see cref="Fonts.FontAtlas"/> das fontes do PS1, sem contorno e sem borda suave (as letras ficam no índice 15, a
    /// cor cheia). O atlas vai para 8 bits num retângulo de lados potência de 2 (o GS pede), com a paleta: 0 transparente
    /// (alfa 0), 1..15 do preto ao branco (alfa 0x80). Grava também o texto de teste e quantos pixels de cor cheia ele
    /// acende (a conta que o TEXTOTEST confere na tela). Devolve as letras do atlas.
    /// </summary>
    public static int GerarFonte(string projectDir, List<string> problemas)
    {
        Ps2ProjetoInfo info = Info(projectDir) ?? new Ps2ProjetoInfo();
        string? arq = Fonts.FontAtlas.ResolveSource(projectDir, info.Fonte);
        Fonts.FontAtlas? at = null;
        if (arq == null) problemas.Add($"A fonte '{info.Fonte}' não foi achada (tools/fonts ou o projeto): o jogo fica sem texto.");
        else
        {
            try
            {
                at = Fonts.FontAtlas.Build(arq, new Fonts.GameFontDef { Size = Math.Clamp(info.FonteTamanho, 6, 40), Smooth = false, Outline = 0 });
            }
            catch (Exception e) when (e is InvalidDataException or ArgumentException or IOException)
            {
                problemas.Add($"A fonte '{info.Fonte}' não abriu ({e.Message}): o jogo fica sem texto.");
            }
        }
        var sb = new StringBuilder();
        sb.Append("/* AUTO-GERADO pelo PS1 Engine Studio (Ps2Projeto.GerarFonte): a fonte do texto do jogo. Não edite. */\n");
        sb.Append("#include \"texto.h\"\n\n");
        int w = 0, h = 0, letras = 0, pixels = 0;
        if (at != null)
        {
            w = 8;
            while (w < at.Width) w *= 2;
            h = 8;
            while (h < at.Height) h *= 2;
            var idx = new byte[w * h];
            for (int y = 0; y < at.Height; y++)
            {
                for (int x = 0; x < at.Width; x++) idx[y * w + x] = at.Pixels[y * at.Width + x];
            }
            var clut = new uint[256];
            for (int k = 1; k < 16; k++)
            {
                uint v = (uint)Math.Round((k == 1 ? 0 : (k - 1) / 14f) * 255);
                clut[PosicaoClut(k)] = v | (v << 8) | (v << 16) | (0x80u << 24);
            }
            sb.Append(CultureInfo.InvariantCulture, $"const int g_FonteLargura = {w}, g_FonteAltura = {h};\n");
            sb.Append(CultureInfo.InvariantCulture, $"const int g_FonteAscent = {at.Ascent}, g_FonteLinha = {at.LineHeight};\n");
            sb.Append("const unsigned char g_FonteTex[] __attribute__((aligned(16))) = {");
            sb.Append(string.Join(",", idx.Select(b => b.ToString(CultureInfo.InvariantCulture))));
            sb.Append("};\nconst unsigned int g_FonteClut[256] __attribute__((aligned(16))) = {");
            sb.Append(string.Join(",", clut.Select(c => "0x" + c.ToString("X8", CultureInfo.InvariantCulture) + "u")));
            sb.Append("};\nconst Ps2Letra g_FonteLetras[] = {\n");
            foreach (Fonts.FontGlyph g in at.Glyphs.OrderBy(g => g.Code))
            {
                sb.Append(CultureInfo.InvariantCulture, $"    {{ {g.Code}, {g.U}, {g.V}, {g.W}, {g.H}, {g.XOff}, {g.YOff}, {g.Advance} }},\n");
                letras++;
            }
            sb.Append("};\n");
            foreach (int c in Fonts.FontAtlas.Codes(TextoTeste))
            {
                if ((at.Find(c) ?? at.Find('?')) is not { } g) continue;
                for (int y = 0; y < g.H; y++)
                {
                    for (int x = 0; x < g.W; x++) pixels += at.Pixels[(g.V + y) * at.Width + g.U + x] == 15 ? 1 : 0;
                }
            }
        }
        else
        {
            sb.Append("const int g_FonteLargura = 0, g_FonteAltura = 0, g_FonteAscent = 0, g_FonteLinha = 8;\n");
            sb.Append("const unsigned char g_FonteTex[16] __attribute__((aligned(16))) = {0};\nconst unsigned int g_FonteClut[256] __attribute__((aligned(16))) = {0};\n");
            sb.Append("const Ps2Letra g_FonteLetras[1] = { { 0, 0, 0, 0, 0, 0, 0, 0 } };\n");
        }
        sb.Append(CultureInfo.InvariantCulture, $"const int g_FonteLetrasCount = {letras};\n");
        sb.Append(CultureInfo.InvariantCulture, $"const char g_TextoTeste[] = \"{CUtf8(TextoTeste)}\";\n");
        sb.Append(CultureInfo.InvariantCulture, $"const int g_TextoTestePixels = {pixels};\n");
        Directory.CreateDirectory(Path.Combine(projectDir, "src"));
        File.WriteAllText(Path.Combine(projectDir, "src", "fonte_ps2.c"), sb.ToString());
        return letras;
    }

    /// <summary>Um texto como string do C em UTF-8: o ASCII como está e os outros bytes em \ooo (octal, sem ambiguidade).</summary>
    public static string CUtf8(string s)
    {
        var sb = new StringBuilder();
        foreach (byte b in Encoding.UTF8.GetBytes(s))
        {
            if (b is >= 0x20 and < 0x7F && b != '"' && b != '\\' && b != '?') sb.Append((char)b);
            else sb.Append('\\').Append(Convert.ToString(b, 8).PadLeft(3, '0'));
        }
        return sb.ToString();
    }

    // ------------------------------------------------------------------ compilar e rodar

    /// <summary>Gera os modelos e compila com o ps2dev (o make no nome curto da pasta). O ELF fica em build/jogo.elf.
    /// <paramref name="fita"/>: "gravar" ou "repetir" para os builds da fita (item 49k, <see cref="Ps2Fita"/>).</summary>
    /// <summary>O menor teto do personagem que cabe no projeto (LP2): o maior dos personagens gerados (o jogador no
    /// <c>src/personagem_ia.c</c> e os atores no <c>src/atores_ia.c</c>, o 1º número de cada <c>const PersIa</c>), no mínimo
    /// 2.048 (o boneco tem 216) e no máximo os 13.500 de sempre.</summary>
    public static int PersMaxDoProjeto(string projectDir)
    {
        int maior = 0;
        foreach (string nome in new[] { "personagem_ia.c", "atores_ia.c" })
        {
            string arq = Path.Combine(projectDir, "src", nome);
            if (!File.Exists(arq)) continue;
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(arq), @"const PersIa \w+ = \{\s*(\d+),"))
                maior = Math.Max(maior, int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture));
        }
        return Math.Clamp((maior + 255) / 256 * 256, 2048, 13500);
    }

    public static Ps2Build Compilar(Ps2Ferramentas f, string projectDir, bool limpar = true, bool disco = false, bool depurar = false, string? fita = null, bool? fps = null, Action<string>? aoVivo = null,
                                    bool entrega = false, bool relatorio = false)
    {
        if (entrega && !disco) return new Ps2Build(false, null, [], ["A entrega é o build do disco (disco: true)."], 0);
        var log = new List<string>();
        var problemas = new List<string>();
        // o build de depuração leva o ps2gdb (licença só não comercial): nunca para o disco
        if (depurar && disco) return new Ps2Build(false, null, log, ["O build de depuração (ps2gdb, licença não comercial) não vai para o disco: gere a ISO sem depurar."], 0);
        if (depurar && !File.Exists(Path.Combine(f.Ps2Gdb, "lib", "libps2gdbStub.a")))
            return new Ps2Build(false, null, log, ["Falta o ps2gdb: rode sh tools/ps2_setup/ps2gdb.sh (licença só não comercial: só para depurar)."], 0);
        if (!EhPs2(projectDir)) return new Ps2Build(false, null, log, ["Não é um projeto de PS2 (falta ps2projeto.json)."], 0);
        if (fita is not (null or "gravar" or "repetir")) return new Ps2Build(false, null, log, [$"A fita é \"gravar\" ou \"repetir\" (veio \"{fita}\")."], 0);
        if (fita != null && disco) return new Ps2Build(false, null, log, ["Os builds da fita são para o Play! e o ps2link, não para o disco."], 0);
        if (fita != null && !TemHeader(projectDir, "fita.h"))
            return new Ps2Build(false, null, log, ["Este projeto não tem o src/fita.h (a fita): atualize a engine do projeto."], 0);
        // o ps2gl é LGPL-2.1: no ELF do disco ele ficaria junto do jogo num arquivo só, e a licença pede que quem tem o jogo
        // possa trocar a biblioteca. O disco sai pelo desenho vu1 ou ee (item 37)
        if (disco && string.Equals((Info(projectDir)?.Desenho ?? "vu1").Trim(), "ps2gl", StringComparison.OrdinalIgnoreCase))
            return new Ps2Build(false, null, log, [Ps2Opcoes.Ps2glForaDoDisco], 0);
        if (!f.ProntoParaCompilar) return new Ps2Build(false, null, log, [.. f.Status().Where(s => !s.Pronta && s.Nome != "emulador Play!").Select(s => $"{s.Nome}: {s.Detalhe}")], 0);
        int modelos = GerarModelos(projectDir, problemas, out string oclusaoTerreno, out int texturasVram);
        int sons = TemHeader(projectDir, "som.h") ? GerarSons(projectDir, problemas) : 0; // projetos antigos não têm o som
        int filmes = TemHeader(projectDir, "filme3d.h") ? Filme3d.Filme3dExportar.GerarPs2(projectDir, problemas) : 0; // o Filme 3D (item 54d): antes do lip-sync, que lê a pasta disco/
        int bocas = TemHeader(projectDir, "boca.h") ? GerarBoca(projectDir, problemas) : 0; // o lip-sync (item 52b)
        if (TemHeader(projectDir, "texto.h")) GerarFonte(projectDir, problemas);
        // o jogo 2D (item 51e, engines/ps2/modelo2d): as fases, os sprites, as texturas e os sons do jogo2d.json
        if (File.Exists(Path.Combine(projectDir, "src", "tela2d.h")) && !Jogo2d.Jogo2dGerador.Gerar(projectDir, Jogo2d.Console2d.Ps2, problemas))
            return new Ps2Build(false, null, log, problemas, modelos, sons);
        int script = TemHeader(projectDir, "script.h") ? GerarScript(projectDir, problemas) : 0;
        int intro = TemHeader(projectDir, "tela_video.h") ? GerarVideos(projectDir, disco, problemas) : 0;
        int musica = TemHeader(projectDir, "musica.h") ? Ps2Musica.Gerar(projectDir, problemas) : 0;
        int personagem = TemHeader(projectDir, "personagem_ia.h") ? Ps2Personagem.Gerar(projectDir, problemas, disco) : 0;
        if (TemHeader(projectDir, "ator.h")) Ps2Atores.Gerar(projectDir, problemas); // os inimigos e NPCs animados (item 49f)
        int terreno = TemHeader(projectDir, "terreno_ia.h") ? Ps2Terreno.Gerar(projectDir, problemas, oclusaoTerreno) : 0;
        if (TemHeader(projectDir, "icone_ia.h")) Ps2Icone.Gerar(projectDir, problemas);
        if (TemHeader(projectDir, "imagem.h")) Ps2Imagens.Gerar(projectDir, problemas);
        // a abertura em fases (M12): a tabela do "abertura" do ps2projeto.json; com uma fase errada, o build para
        if (TemHeader(projectDir, "abertura.h") && !Ps2Abertura.Gerar(projectDir, Info(projectDir), problemas))
            return new Ps2Build(false, null, log, problemas, modelos, sons);
        int sprites = TemHeader(projectDir, "sprite3d.h") ? Ps2Sprites.Gerar(projectDir, problemas) : 0; // projetos antigos não têm os sprites
        if (File.Exists(Path.Combine(projectDir, "src", "avisos_ia.c"))) Ps2Avisos.GerarC(projectDir); // as atribuições dos assets nos créditos
        int dados = TemHeader(projectDir, "dados.h") ? GerarDados(projectDir, disco, problemas) : 0; // o ps2.dados (item 55)
        if (TemHeader(projectDir, "param_ia.h")) GerarParametros(projectDir, problemas); // CP1: o parametros.json
        if (dados > 0) log.Add($"Dados (a pasta dados/): {dados} bytes {(disco ? "no disco (DADOS/)" : "no ELF")}.");
        log.Add($"Modelos da Produção IA no jogo: {modelos}; sons: {sons}; script Lua: {script} bytes; intro: {intro} bytes; música: {musica} eventos; personagem: {(personagem > 0 ? $"{personagem / 3} triângulos" : "o boneco da engine")}; terreno: {(terreno > 0 ? $"{terreno} triângulos" : "o chão de xadrez")}; sprites 2D: {sprites} atlas; lip-sync: {bocas} fala(s); filmes 3D: {filmes}.");
        // CT1: o que o jogo pede e não tem; no build do disco, o aprovado passa a "no disco"
        foreach (string w in Producao.ConteudoDoJogo.AvisosDoBuild(projectDir)) log.Add("Aviso: " + w);
        if (disco) Producao.ConteudoDoJogo.MarcarNoDisco(projectDir);
        // o jogo do disco carrega os objetos e os sons do PACOTE.BIN (o Makefile troca os .c gerados pelo vazio_ia.c)
        if (disco && !TemHeader(projectDir, "pacote.h"))
            return new Ps2Build(false, null, log, ["Este projeto não tem o src/pacote.h: crie de novo pelo modelo para usar os assets pelo disco."], modelos, sons);
        string desenho = (Info(projectDir)?.Desenho ?? "vu1").Trim().ToLowerInvariant();
        if (!Desenhos.Contains(desenho))
            return new Ps2Build(false, null, log, [$"ps2projeto.json: \"desenho\": \"{desenho}\" não existe; use {string.Join(" ou ", Desenhos)}."], modelos, sons);
        string tela = (Info(projectDir)?.Tela ?? "32").Trim();
        if (tela is not ("32" or "16"))
            return new Ps2Build(false, null, log, [$"ps2projeto.json: \"tela\": \"{tela}\" não existe; use 32 ou 16."], modelos, sons);
        tela = TelaEscolhida(tela, desenho, texturasVram, out string? motivoTela);
        if (motivoTela != null) log.Add("Tela (MJ2): " + motivoTela + ".");
        string video = (Info(projectDir)?.ModoVideo ?? "480i").Trim().ToLowerInvariant(), larga = (Info(projectDir)?.TelaLarga ?? "auto").Trim().ToLowerInvariant();
        if (!ModosVideo.Contains(video))
            return new Ps2Build(false, null, log, [$"ps2projeto.json: \"modoVideo\": \"{video}\" não existe; use {string.Join(", ", ModosVideo)}."], modelos, sons);
        if (!TelasLargas.Contains(larga))
            return new Ps2Build(false, null, log, [$"ps2projeto.json: \"telaLarga\": \"{larga}\" não existe; use {string.Join(", ", TelasLargas)}."], modelos, sons);
        int demoSeg = Info(projectDir)?.Demonstracao ?? 20;
        if (demoSeg != 0 && demoSeg is < 5 or > 120)
            return new Ps2Build(false, null, log, [$"ps2projeto.json: \"demonstracao\": {demoSeg} s; use de 5 a 120 s parado no título (0 = desligada)."], modelos, sons);
        string recorte = (Info(projectDir)?.Recorte ?? "ee").Trim().ToLowerInvariant();
        if (recorte is not ("ee" or "vu1"))
            return new Ps2Build(false, null, log, [$"ps2projeto.json: \"recorte\": \"{recorte}\" não existe; use ee ou vu1."], modelos, sons);
        string skinBorda = (Info(projectDir)?.SkinNaBorda ?? "ee").Trim().ToLowerInvariant();
        // (DT-300) "vu1recorte": o skin pela VU1 com o triângulo cortado no plano próximo (a entrada SkinRecorte; exata, mas a
        // VU1 trabalha mais: no Farol, um ator de 2.000 triângulos na borda levou a VU1 de 12 a 18,6 ms)
        if (skinBorda is not ("ee" or "vu1" or "vu1recorte"))
            return new Ps2Build(false, null, log, [$"ps2projeto.json: \"skinNaBorda\": \"{skinBorda}\" não existe; use ee, vu1 ou vu1recorte."], modelos, sons);
        int pacoteKb = Info(projectDir)?.PacoteKb ?? 0, naTela = Info(projectDir)?.PersonagensNaTela ?? 0;
        if (naTela < 0 || naTela > Ps2ProjetoInfo.PersonagensNaTelaMax)
            return new Ps2Build(false, null, log, [$"ps2projeto.json: \"personagensNaTela\": {naTela} fora de 0 a {Ps2ProjetoInfo.PersonagensNaTelaMax} (as entidades ao mesmo tempo)."], modelos, sons);
        // HE12: a cadeia da VIF1 pelo projeto (0 = os 24.000 qwords da engine)
        int vu1Kb = Info(projectDir)?.PacoteVu1Kb ?? 0;
        if (vu1Kb != 0 && (vu1Kb < Ps2ProjetoInfo.PacoteVu1KbMinimo || vu1Kb > Ps2ProjetoInfo.PacoteVu1KbMaximo))
            return new Ps2Build(false, null, log, [$"ps2projeto.json: \"pacoteVu1Kb\": {vu1Kb} fora de {Ps2ProjetoInfo.PacoteVu1KbMinimo} a {Ps2ProjetoInfo.PacoteVu1KbMaximo} (0 = o padrão da engine; o VU1PICO do registro mostra o pico do jogo)."], modelos, sons);
        if (vu1Kb != 0 && desenho != "vu1")
            return new Ps2Build(false, null, log, ["ps2projeto.json: o \"pacoteVu1Kb\" é do desenho vu1."], modelos, sons);
        // HE2: quantos objetos o jogo aceita (0 = os 64 da engine)
        int modelosMax = Info(projectDir)?.ModelosMax ?? 0;
        if (modelosMax != 0 && (modelosMax < MaxModelos || modelosMax > Ps2ProjetoInfo.ModelosMaxMaximo))
            return new Ps2Build(false, null, log, [$"ps2projeto.json: \"modelosMax\": {modelosMax} fora de {MaxModelos} a {Ps2ProjetoInfo.ModelosMaxMaximo} (0 = os {MaxModelos} da engine)."], modelos, sons);
        // HE2 etapa 2: o modo sala do pacote (só vale no build do disco, onde há o PACOTE.BIN)
        int salaKb = Info(projectDir)?.PacoteSalaKb ?? 0, vramSalaKb = Info(projectDir)?.VramSalaKb ?? 0;
        if (Ps2ProjetoInfo.ErroModoSala(salaKb, vramSalaKb) is string erroSala)
            return new Ps2Build(false, null, log, [erroSala], modelos, sons);
        if (salaKb > 0 && desenho == "ps2gl")
            return new Ps2Build(false, null, log, ["ps2projeto.json: o \"pacoteSalaKb\" (os objetos por sala) não existe no desenho ps2gl."], modelos, sons);
        // DS11 c (20/11): o modelo da luz, o quadro em paralelo e o UCAB, que antes só o make da linha de comando mudava
        string luz = (Info(projectDir)?.Luz ?? "sh").Trim().ToLowerInvariant();
        if (luz is not ("sh" or "hl"))
            return new Ps2Build(false, null, log, [$"ps2projeto.json: \"luz\": \"{luz}\" não existe; use sh ou hl (Half-Lambert)."], modelos, sons);
        bool sobrepor = Info(projectDir)?.Sobrepor == true, ucab = Info(projectDir)?.Ucab == true, fieldRender = Info(projectDir)?.FieldRender == true;
        if (sobrepor && desenho != "vu1")
            return new Ps2Build(false, null, log, ["ps2projeto.json: \"sobrepor\" (o quadro em paralelo) só existe com o desenho pela VU1."], modelos, sons);
        // as combinações que a engine não aceita (as mesmas que a janela do PS2 mostra ao escolher: Ps2Opcoes)
        if (Ps2Opcoes.Erros(desenho, tela, recorte, skinBorda, pacoteKb) is [string erroOpcao, ..])
            return new Ps2Build(false, null, log, [erroOpcao], modelos, sons);
        log.AddRange(Ps2Opcoes.Avisos(desenho, video, lembrarDisco: false).Select(a => "⚠ " + a));
        log.Add($"Desenho: {desenho}; tela de {tela} bits; vídeo {video}; tela larga {larga}; recorte {recorte}; personagem na borda pelo {skinBorda}; pacote do quadro {(pacoteKb > 0 ? pacoteKb + " KB" : "o pior caso")}.");
        string? liteHomeMake = null;
        string? liteEeLibMake = null;
        bool usarLiteBin = f.LiteHome != null && (Environment.GetEnvironmentVariable("PS2ENGINE_LITE") == "1" || !File.Exists(Path.Combine(projectDir, "src", "main.c")));
        if (usarLiteBin)
        {
            string mkPath = Path.Combine(projectDir, "Makefile");
            if (!File.Exists(mkPath) || !File.ReadAllText(mkPath).Contains("LITE_ENGINE", StringComparison.Ordinal))
                return new Ps2Build(false, null, log, ["O Makefile deste projeto PS2 ainda não suporta o modo binário Lite (LITE_ENGINE). Atualize o projeto antes de compilar."], modelos, sons);
            var (variante, erroVariante) = Ps2LiteVariantes.Selecionar(f.LiteHome!, Info(projectDir), disco, depurar, tela);
            if (variante == null)
                return new Ps2Build(false, null, log, [erroVariante ?? "Variante PS2 Lite não encontrada."], modelos, sons);
            liteHomeMake = Ps2Ferramentas.SemEspacos(f.LiteHome!).Replace('\\', '/');
            liteEeLibMake = Ps2Ferramentas.SemEspacos(Path.Combine(f.LiteHome!, variante.Arquivo.Replace('/', Path.DirectorySeparatorChar))).Replace('\\', '/');
            log.Add($"SDK PS2 Lite: variante {variante.Id}");
        }
        string dir = Ps2Ferramentas.SemEspacos(projectDir);
        string make = Ps2Ferramentas.Make(f.LiteHome)!;
        foreach (string alvo in limpar ? new[] { "clean", "all" } : ["all"])
        {
            var psi = new ProcessStartInfo(make) { WorkingDirectory = dir, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            psi.ArgumentList.Add(alvo);
            if (usarLiteBin)
            {
                psi.ArgumentList.Add("LITE_ENGINE=1");
                psi.ArgumentList.Add("LITE_HOME=" + liteHomeMake!);
                psi.ArgumentList.Add("LITE_EE_LIB=" + liteEeLibMake!);
            }
            if (disco) psi.ArgumentList.Add("PS2_ASSETS_DISCO=1");
            if (depurar)
            {
                psi.ArgumentList.Add("DEPURAR=1");
                psi.ArgumentList.Add("PS2GDB=" + Ps2Ferramentas.SemEspacos(f.Ps2Gdb).Replace('\\', '/'));
            }
            psi.ArgumentList.Add("DESENHO=" + desenho);
            psi.ArgumentList.Add("TELA=" + tela);
            psi.ArgumentList.Add("RECORTE=" + recorte);
            psi.ArgumentList.Add("SKINBORDA=" + skinBorda);
            if (pacoteKb > 0) psi.ArgumentList.Add("PACOTE_KB=" + pacoteKb.ToString(CultureInfo.InvariantCulture));
            if (naTela > 0) psi.ArgumentList.Add("PERSONAGENS=" + naTela.ToString(CultureInfo.InvariantCulture));
            if (vu1Kb > 0) psi.ArgumentList.Add("VU1KB=" + vu1Kb.ToString(CultureInfo.InvariantCulture));
            if (modelosMax > 0) psi.ArgumentList.Add("MODELOS=" + modelosMax.ToString(CultureInfo.InvariantCulture));
            if (salaKb > 0 && disco)
            {
                psi.ArgumentList.Add("PACOTE_SALA_KB=" + salaKb.ToString(CultureInfo.InvariantCulture));
                psi.ArgumentList.Add("VRAM_SALA_KB=" + (vramSalaKb > 0 ? vramSalaKb : Ps2ProjetoInfo.VramSalaKbPadrao).ToString(CultureInfo.InvariantCulture));
            }
            psi.ArgumentList.Add("VIDEO=" + video);
            psi.ArgumentList.Add("LARGA=" + larga);
            psi.ArgumentList.Add("MENU=" + (Info(projectDir)?.Menu == true ? "sim" : "nao"));
            psi.ArgumentList.Add("DEMO_SEGUNDOS=" + (Info(projectDir)?.Demonstracao ?? 20).ToString(CultureInfo.InvariantCulture));
            // RM2: o HTTPS roda sobre a rede (o REDE=sim vem junto)
            bool https = Info(projectDir)?.Https == true;
            psi.ArgumentList.Add("REDE=" + (Info(projectDir)?.Online == true || https ? "sim" : "nao"));
            psi.ArgumentList.Add("HTTPS=" + (https ? "sim" : "nao"));
            psi.ArgumentList.Add("QUEDA30=" + (Info(projectDir)?.Queda30 == true ? "sim" : "nao"));
            psi.ArgumentList.Add("MULTITAP=" + (Info(projectDir)?.Multitap == true ? "sim" : "nao"));
            // DS11 c: só quando o projeto pede (sem o campo, o make fica com o padrão dele: LUZ=sh, SOBREPOR=nao, UCAB=nao)
            if (luz != "sh") psi.ArgumentList.Add("LUZ=" + luz);
            if (sobrepor) psi.ArgumentList.Add("SOBREPOR=sim");
            if (ucab) psi.ArgumentList.Add("UCAB=sim");
            if (fieldRender) psi.ArgumentList.Add("FIELD=sim");
            if (fita != null) psi.ArgumentList.Add("FITA=" + fita);
            // o FPS no canto da tela (fps.h): nos builds de teste; a ISO final do jogo (disco) vai sem
            psi.ArgumentList.Add("FPS=" + ((fps ?? !disco) ? "sim" : "nao"));
            // a ISO de entrega (17/11): sem os autotestes do boot e do laço (no console eles paravam o jogo no meio)
            if (entrega)
            {
                psi.ArgumentList.Add("ENTREGA=sim");
                psi.ArgumentList.Add("PERS_MAX=" + PersMaxDoProjeto(projectDir).ToString(CultureInfo.InvariantCulture)); // LP2
            }
            // a versão de teste (18/11): o RELATORIO/ ao lado do ELF (relatorio.h), pela aba Apps do OPL
            if (relatorio) psi.ArgumentList.Add("RELATORIO=sim");
            foreach (var (k, v) in f.Ambiente()) psi.Environment[k] = v;
            using var p = Process.Start(psi)!;
            Task<string> e = p.StandardError.ReadToEndAsync();
            // linha por linha: quem pediu vê a compilação andar, em vez de esperar o fim calado
            while (p.StandardOutput.ReadLine() is { } linha)
            {
                if (linha.Length == 0) continue;
                log.Add(linha);
                aoVivo?.Invoke(linha);
            }
            p.WaitForExit();
            string err = e.Result;
            if (aoVivo != null)
                foreach (string l in err.Split('\n', StringSplitOptions.RemoveEmptyEntries)) aoVivo(l.TrimEnd('\r'));
            log.AddRange(err.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.TrimEnd('\r')));
            if (p.ExitCode != 0)
            {
                problemas.Add($"make {alvo} falhou ({p.ExitCode}): " + string.Join(" | ", err.Split('\n').Where(l => l.Contains("error", StringComparison.OrdinalIgnoreCase)).Take(4)));
                return new Ps2Build(false, null, log, problemas, modelos, sons);
            }
        }
        string elf = Path.Combine(projectDir, "build", "jogo.elf");
        if (!File.Exists(elf)) problemas.Add("O make terminou sem gerar build/jogo.elf.");
        else if (disco)
        {
            // depois do make: o "make clean" apaga a pasta build
            var pac = GerarPacote(projectDir, []);
            log.Add($"Pacote do disco: {pac.Modelos} objeto(s), {pac.Sons} som(ns), {pac.Bytes} bytes.");
            Ps2Intro? iv = intro > 0 && !Eh2d(projectDir) ? IntroVideo(projectDir, [], true) : null; // já convertida: vem do cache (o 2D leva no ELF)
            if (iv != null)
            {
                File.WriteAllBytes(Path.Combine(projectDir, "build", ArquivoIntro(iv.Formato)), iv.Dados);
                if (iv.Som != null) File.WriteAllBytes(Path.Combine(projectDir, "build", ArquivoSomIntro), iv.Som);
            }
        }
        else
        {
            // um build normal não deixa assets de outro build irem para o disco
            foreach (string velho in new[] { ArquivoPacote, ArquivoIntro(Ps2FormatoVideo.Theora), ArquivoIntro(Ps2FormatoVideo.Mpeg), ArquivoSomIntro }.Select(a => Path.Combine(projectDir, "build", a)))
                if (File.Exists(velho)) File.Delete(velho);
        }
        // os avisos (objeto ou som que ficou de fora) não reprovam: o build vale pelo ELF
        return new Ps2Build(File.Exists(elf), File.Exists(elf) ? elf : null, log, problemas, modelos, sons);
    }

    /// <summary>
    /// Roda o ELF (ou dá boot pela ISO, se o arquivo for .iso) no Play! (fecha outro Play! aberto antes), espera até <paramref name="esperar"/> pela linha
    /// <paramref name="ate"/> no registro e devolve as linhas. Fecha o Play! no fim se <paramref name="fechar"/>.
    /// </summary>
    public static Ps2Execucao Rodar(Ps2Ferramentas f, string elf, TimeSpan esperar, string ate = "PS2ENGINE:FRAME 300", bool fechar = true)
    {
        if (!File.Exists(f.Play)) return new Ps2Execucao(false, [], "O emulador Play! não está instalado (sh tools/ps2_setup/instalar.sh).");
        if (!File.Exists(elf)) return new Ps2Execucao(false, [], "O ELF não existe: compile antes.");
        FecharPlay();
        GarantirConfigPlay();
        string host = Ps2Ferramentas.PastaHostPlay(), arq = Path.Combine(host, ArquivoLog);
        Directory.CreateDirectory(host);
        if (File.Exists(arq)) File.Delete(arq);
        var psi = new ProcessStartInfo(f.Play) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(f.Play)! };
        // uma ISO dá boot pelo disco (o SYSTEM.CNF); um ELF roda direto
        psi.ArgumentList.Add(elf.EndsWith(".iso", StringComparison.OrdinalIgnoreCase) ? "--disc" : "--elf");
        psi.ArgumentList.Add(Path.GetFullPath(elf));
        using Process p = Process.Start(psi)!;
        var sw = Stopwatch.StartNew();
        List<string> linhas = [];
        while (sw.Elapsed < esperar && !p.HasExited)
        {
            Thread.Sleep(500);
            linhas = LerLog(arq);
            if (linhas.Any(l => l.StartsWith(ate, StringComparison.Ordinal))) break;
        }
        linhas = LerLog(arq);
        if (fechar) FecharPlay();
        return new Ps2Execucao(true, linhas, linhas.Count == 0 ? "O jogo não escreveu nada em host:ps2engine.log." : null);
    }

    /// <summary>
    /// Deixa o Play! no renderizador Vulkan com a leitura da VRAM ligada (<c>config.xml</c> da pasta de dados dele, sem
    /// mexer nas outras preferências). O OpenGL do Play! só devolve um quadrado de 32x32 quando o jogo lê a VRAM; o
    /// Vulkan devolve a memória do GS inteira, e o TELATEST (o jogo lendo a própria tela) precisa disso.
    /// </summary>
    public static void GarantirConfigPlay()
    {
        string arq = Path.Combine(Path.GetDirectoryName(Ps2Ferramentas.PastaHostPlay())!, "..", "config.xml");
        arq = Path.GetFullPath(arq);
        System.Xml.Linq.XDocument doc;
        try
        {
            doc = File.Exists(arq) ? System.Xml.Linq.XDocument.Load(arq) : new System.Xml.Linq.XDocument(new System.Xml.Linq.XElement("Config"));
        }
        catch (System.Xml.XmlException)
        {
            doc = new System.Xml.Linq.XDocument(new System.Xml.Linq.XElement("Config")); // quebrado: o Play! também recomeçaria
        }
        System.Xml.Linq.XElement raiz = doc.Root ?? new System.Xml.Linq.XElement("Config");
        if (doc.Root == null) doc.Add(raiz);
        void Pref(string nome, string tipo, string valor)
        {
            System.Xml.Linq.XElement? e = raiz.Elements("Preference").FirstOrDefault(x => (string?)x.Attribute("Name") == nome);
            if (e == null) raiz.Add(e = new System.Xml.Linq.XElement("Preference", new System.Xml.Linq.XAttribute("Name", nome)));
            e.SetAttributeValue("Type", tipo);
            e.SetAttributeValue("Value", valor);
        }
        Pref("video.gshandler", "integer", "1");
        Pref("renderer.ramreads.enabled", "boolean", "true");
        Pref("ui.pausewhenfocuslost", "boolean", "false"); // senão um clique em outro programa pausa o emulador (e o teste)
        Directory.CreateDirectory(Path.GetDirectoryName(arq)!);
        using var w = System.Xml.XmlWriter.Create(arq, new System.Xml.XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = true });
        doc.Save(w); // sem BOM, como o próprio Play! grava
    }

    private static List<string> LerLog(string arq)
    {
        try
        {
            return File.Exists(arq) ? [.. File.ReadAllLines(arq).Where(l => l.Length > 0)] : [];
        }
        catch (IOException)
        {
            return []; // o Play! está regravando: na próxima volta
        }
    }

    /// <summary>Fecha o Play! (só o emulador; um por vez, porque a pasta host: é uma só).</summary>
    public static void FecharPlay()
    {
        foreach (Process p in Process.GetProcessesByName("Play"))
        {
            try
            {
                p.Kill(entireProcessTree: true);
                p.WaitForExit(5000);
            }
            catch (InvalidOperationException)
            {
                // já fechou
            }
            finally
            {
                p.Dispose();
            }
        }
    }
}
