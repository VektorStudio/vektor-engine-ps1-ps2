package br.ps2engine.captura

/**
 * Os dois modos do app (item 57, aval do usuário em 20/10/2026), escolhidos na tela de abertura ([InicioActivity]):
 * - **🧍 Modelo 3D:** fotos e vídeo de todas as posições da pessoa, para o PC tirar dela um 3D exato (a fotogrametria);
 *   dois jeitos: [Jeito.VOLTA] (outra pessoa anda em volta com o celular) e [Jeito.TRIPE] (o celular parado, a pessoa gira).
 * - **🎬 Filme 3D:** as falas e os movimentos (as tomadas .PSMOV3D) para o personagem agir igual no editor de filme do PC.
 * Cada modo tem o seu passo a passo (o que a voz lê ao abrir), o seu checklist e o seu manual. O pacote leva o [tipo] e o
 * [Jeito] no manifesto, e o Studio manda cada um para o lugar certo (o modelo para a geração do personagem, o filme para
 * a aba 🎬 Filme 3D).
 */
enum class ModoApp(val tipo: String, val titulo: String) {
    MODELO_3D("modelo3d", "🧍 Modelo 3D"),
    FILME_3D("filme3d", "🎬 Filme 3D"),
    ESTUDIO_COMPLETO("estudio_completo", "🎛 Estúdio Completo");

    companion object {
        fun doTipo(t: String?): ModoApp = entries.firstOrNull { it.tipo == t } ?: MODELO_3D
    }
}

/** Os dois jeitos de capturar o Modelo 3D (o [codigo] vai no manifesto; o [modo] é o número antigo do campo "modo"). */
enum class Jeito(val codigo: String, val titulo: String) {
    VOLTA("volta", "Jeito 1: alguém anda em volta com o celular"),
    TRIPE("tripe", "Jeito 2: celular no tripé, a pessoa gira"),
    OBJETO("objeto", "Jeito 3: escanear um objeto ou peça de cenário (360°)");

    companion object {
        fun doCodigo(c: String?): Jeito? = entries.firstOrNull { it.codigo == c }
    }
}

/** O texto de cada modo: o passo a passo (numerado na tela e lido pela voz), o checklist e o manual curto. */
data class Guia(val passos: List<String>, val checklist: List<String>, val manual: List<String>) {
    /** O que a voz fala ao abrir a tela do modo: a 1ª frase de cada passo, em ordem. */
    fun fala(titulo: String): String = "$titulo. " + passos.mapIndexed { i, p -> "Passo ${i + 1}: ${p.substringBefore(". ").trimEnd('.')}." }.joinToString(" ")
}

object Guias {
    val MODELO_VOLTA = Guia(
        passos = listOf(
            "A pessoa fica de pé no meio da sala, em pose A: braços a quarenta graus do corpo, pés na largura dos ombros. Ela não se mexe até o fim.",
            "Quem fotografa fica a uns um metro e meio dela, de frente, com o celular na altura do peito, e toca em começar. A primeira foto é a de frente.",
            "Ande devagar em volta da pessoa, sempre com ela no meio da tela. O app tira as fotos sozinho a cada passo e diz para que lado andar e quantas fotos faltam.",
            "Volta 1 na altura do peito, volta 2 com o celular na altura dos joelhos, volta 3 com o braço esticado acima da cabeça, apontando para baixo.",
            "No fim, a volta do vídeo: mais uma volta na altura do peito, gravando, para o PC ter vistas a mais.",
            "Mande ao PC pelo Wi-Fi ou pelo .zip. No Studio: aba Captura, 📐 Modelo 3D exato.",
        ),
        checklist = listOf(
            "Luz forte e por igual (de dia, perto da janela, ou com as luzes todas acesas), sem sombra dura no rosto.",
            "Roupa justa e fosca, com estampa ou textura (o liso brilhante e o preto chapado não casam nas fotos).",
            "Cabelo preso ou parado; sem óculos escuros e sem nada solto balançando.",
            "Uns 1,5 m livres em volta da pessoa para andar; nada no chão no caminho.",
            "Chão com alguma textura (tapete, piso com desenho) ajuda o ARCore a seguir o celular.",
            "A pessoa fica parada em pose A do começo ao fim (umas 3 voltas, uns 4 minutos).",
            "O \"Google Play Services para AR\" atualizado (o ARCore dá a posição de cada foto e a profundidade).",
        ),
        manual = listOf(
            "Para que serve: as fotos de todos os lados viram, no PC, uma malha exata da pessoa (o COLMAP acha de onde saiu cada foto e o OpenMVS faz a malha e a pele). O Studio guarda a malha exata e cada console recebe a versão reduzida (PS2: até 4.500 triângulos o jogador, 2.000 um ator; PS1: peças rígidas).",
            "As travas: ao começar, o app prende a exposição em 1/250 s e o branco, para a pele ter o mesmo tom em todas as fotos.",
            "A cobertura: 36 fatias de 10° em cada uma das 3 alturas. O app só fotografa a fatia que ainda falta, com a pessoa no meio da tela, a 1 a 2,5 m e a imagem nítida (sem tremer). A barra mostra quanto já foi coberto.",
            "A pose de cada foto vem do ARCore (o celular sabe onde está); no PC ela põe a malha em metros e de pé. A profundidade do ARCore confere a escala.",
            "O botão ARCORE escolhe o jeito: COMPARTILHADA (com as travas, o melhor) ou NORMAL (sem as travas: serve quando a compartilhada não abre no celular; o app troca sozinho e avisa).",
            "Sem o ARCore (celular fora da lista), o app guia pela bússola do celular e o PC usa a sua altura para a escala.",
        ),
    )

    val MODELO_TRIPE = Guia(
        passos = listOf(
            "Confira o checklist e ponha o celular no tripé, reto, a 1,20 m do chão.",
            "Toque em escanear o ambiente com a sala vazia (botão 5).",
            "Toque em iniciar sessão (6) e vá até a marca A. Daí para a frente, siga só a voz.",
            "Em T, depois girando devagar no ritmo do metrônomo (6 segundos por quarto de volta: mais vistas para o PC), o close do rosto e os gestos.",
            "No fim, diga o que a IA deve criar e \"encerrar sessão\". Mande ao PC pelo Wi-Fi (7) ou pelo .zip.",
        ),
        checklist = CHECKLIST,
        manual = listOf(
            "Para que serve: o jeito de quem está sozinho. O celular parado vê a pessoa girar; o PC recorta a pessoa de cada quadro do vídeo (a máscara) e a fotogrametria trata como se a câmera andasse em volta.",
            "Mais vistas: cada quarto de volta dura 6 segundos (antes 4): 24 segundos de volta, umas 360 imagens de análise e o vídeo inteiro em 1080p.",
            "O mesmo pacote também gera o personagem pelo jeito antigo (o corpo pela silhueta, 🧍 Gerar personagem), que não precisa do COLMAP.",
        ),
    )

    val MODELO_OBJETO = Guia(
        passos = listOf(
            "Coloque o objeto em cima de uma mesa ou chão com boa textura e espaço livre em volta.",
            "Informe a altura aproximada do objeto em metros (ex: 0.50 para 50 cm) e toque em começar.",
            "Ande devagar em volta do objeto em 3 alturas (meio, baixo e acima) deixando o app capturar os ângulos.",
            "Finalize com a volta de vídeo e mande ao PC pelo Wi-Fi ou .zip. No Studio, o objeto vira malha 3D pronta sem recorte de pessoa.",
        ),
        checklist = listOf(
            "Objeto sem reflexo forte de espelho ou vidro transparente.",
            "Superfície abaixo do objeto com detalhes (papel de jornal, tapete ou madeira ajuda o rastreamento).",
            "Iluminação difusa sem sombras duras mudando de lado.",
            "Não encoste nem mova o objeto durante as 3 voltas.",
            "Mantenha o objeto inteiro dentro do quadro em todas as fotos.",
        ),
        manual = listOf(
            "Para que serve: escanear cadeiras, caixas, estátuas, baús, itens ou peças de cenário direto pela câmera do celular.",
            "No PC, a fotogrametria reconstrói o objeto inteiro sem tentar recortar silhueta humana.",
        ),
    )

    val FILME = Guia(
        passos = listOf(
            "Quem filma segura o celular com a câmera traseira apontada para o ator, a uns 2 metros.",
            "Toque em gravar tomada. O ator fala e se mexe; o app grava o corpo, o rosto, as mãos, a voz e o caminho do celular.",
            "Toque em parar. Grave quantas tomadas quiser.",
            "Mande ao PC pelo Wi-Fi. No Studio, as tomadas vão sozinhas para a aba 🎬 Filme 3D, onde o personagem age igual.",
        ),
        checklist = listOf(
            "O personagem do ator já existe no projeto (pelo Modelo 3D ou pela Produção IA).",
            "Luz boa no rosto (as 52 feições do rosto precisam ver a boca e os olhos).",
            "O ator inteiro na tela, com as mãos à vista quando forem gesticular.",
            "Microfone perto (o do celular serve; o fone Bluetooth não grava junto da câmera).",
            "Ambiente quieto: o som da tomada vai para o filme.",
            "O \"Google Play Services para AR\" atualizado (a câmera virtual segue o caminho do celular).",
        ),
        manual = listOf(
            "Para que serve: as falas e os movimentos. No PC, o personagem faz o mesmo, na posição que você escolher no editor de filme 3D, com as falas, os gestos, as expressões, o fundo e os sons, e sai num formato que o PS1 e o PS2 rodam.",
            "Cada tomada vira um arquivo .PSMOV3D (o corpo, as 52 feições, o olhar, as duas mãos, a câmera e o áudio no mesmo relógio).",
            "Os efeitos ficam no PC: na linha do tempo, só o flash; o resto (tremor, filtros, partículas) é das engines, no jogo.",
        ),
    )

    val ESTUDIO_COMPLETO = Guia(
        passos = listOf(
            "Aponte a câmera traseira para a pessoa (ou troque para a selfie) a cerca de 2 metros, de corpo inteiro.",
            "Ligue ou desligue corpo, mãos, rosto e áudio conforme o celular. Se o aparelho esquentar, desligue mãos ou rosto.",
            "Toque em AO VIVO para transmitir corpo, mãos, rosto, olhar e câmera direto para o Studio no PC em tempo real.",
            "Toque em GRAVAR TOMADA para salvar tudo sincronizado em .PSMOV3D (e em FOTO para registrar fotos de referência).",
            "Ao terminar, mande tudo pelo Wi-Fi ou pelo .zip para o PC (o Studio aceita direto na aba Captura / Filme 3D).",
        ),
        checklist = listOf(
            "Luz uniforme no corpo e no rosto (as mãos e as 52 feições dependem de boa iluminação).",
            "Celular e PC na mesma rede Wi-Fi para transmissão ao vivo e atualização OTA.",
            "Google Play Services para AR atualizado (opcional: sem ARCore, o app usa a câmera comum parada).",
            "Ambiente quieto se for gravar áudio junto da tomada.",
            "Deixe o Studio aberto no PC (aba Captura > Prévia ao vivo) para ver e gravar o movimento em tempo real.",
        ),
        manual = listOf(
            "Bloco unificado: reúne captura de corpo (32 pontos), mãos (21×2), rosto (52 feições + íris), câmera ARCore, áudio WAV, fotos de referência, transmissão ao vivo UDP e envio Wi-Fi/ZIP em uma única tela.",
            "O arquivo gravado é o mesmo .PSMOV3D versão 1 lido pelo Studio, pelo PS2 (filme3d.c) e pelo PS1 (cutscene.c).",
            "Compatibilidade: funciona em celulares Android 8.0+ (ARM 64 bits e 32 bits). Sem ARCore, cai automaticamente para CameraX.",
            "Atualização OTA: o app consulta o servidor HTTP do Studio na rede local (porta 47323), baixa o APK, confere o SHA-256 e instala sobre a versão atual.",
        ),
    )

    fun de(modo: ModoApp, jeito: Jeito?): Guia = when (modo) {
        ModoApp.ESTUDIO_COMPLETO -> ESTUDIO_COMPLETO
        ModoApp.FILME_3D -> FILME
        ModoApp.MODELO_3D -> when (jeito) {
            Jeito.TRIPE -> MODELO_TRIPE
            Jeito.OBJETO -> MODELO_OBJETO
            else -> MODELO_VOLTA
        }
    }

    /** O nome do checklist guardado no celular (um por modo e jeito). */
    fun chave(modo: ModoApp, jeito: Jeito?): String = when {
        modo == ModoApp.ESTUDIO_COMPLETO -> "checklist_estudio"
        modo == ModoApp.FILME_3D -> "checklist_filme"
        jeito == Jeito.VOLTA -> "checklist_volta"
        jeito == Jeito.OBJETO -> "checklist_objeto"
        else -> "checklist"
    }
}
