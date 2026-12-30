# Ecossistema de captura: celular → PC (IA) → pacote → PS2

**Especificação de 2026-10-14, implementada em 2026-10-17** (as fases B, C e D, com o aval "Implemente!" do usuário):
o que foi feito, onde e com que prova está na **seção 9**; o passo a passo de uso, em [CAPTURA_GUIA.md](CAPTURA_GUIA.md).
O pedido original foi corrigido em quatro pontos (seção 0).

## 0. O que mudou do pedido original (e por quê)

| Pedido | Nesta especificação | Por quê |
|---|---|---|
| Engine "compatível com PSn00bSDK" | **ps2sdk** (a engine de `engines/ps2/modelo3d`) | O PSn00bSDK é o SDK do **PS1**. A engine de PS2 do projeto usa o ps2sdk (aberto, AFL-2.0) |
| Matemática em ponto fixo 16.16 | **float de 32 bits** | O EE tem FPU de precisão simples e a VU0/VU1 são vetoriais em float; o ponto fixo seria mais lento e a regra do projeto (Anexo D do documento mestre) é só `float` |
| SMPL-X, CLIFF | **Anny** (NAVER, Apache-2.0) para o corpo paramétrico | SMPL/SMPL-X (e o CLIFF, que depende deles) têm licença só para pesquisa; o usuário recusou modelos não comerciais |
| InstantMesh / modelos que pedem CUDA | **ONNX Runtime (DirectML)** ou **PyTorch ROCm no Windows** | A placa desta máquina é uma **AMD Radeon RX 9060 XT** (RDNA 4, sem CUDA). O PyTorch da AMD para Windows (ROCm 7.2) lista a RX 9060 XT; os modelos com núcleos CUDA próprios (nvdiffrast, spconv) não rodam |
| YOLO-Pose | **MediaPipe Pose Landmarker** (Apache-2.0) | O YOLO da Ultralytics é AGPL-3.0 (ou licença paga) |

## 1. Visão geral

```mermaid
flowchart LR
  subgraph Celular["App Android (.APK)"]
    V[Voz: TTS + STT] --> G[Roteiro guiado]
    C[Câmera] --> Q[Quality gating]
    Q -->|aprovado| G
    C --> P[MediaPipe Pose: esqueleto]
    C --> S[Segmentação: modo 1 ou 2]
    G --> R[Gravação: frente, perfis, costas, selfies]
    P --> J[esqueleto.json]
    R --> M[manifesto.json + SHA-256]
    J --> M
  end
  M -- "Wi-Fi: HTTP local" --> PC
  subgraph PC["PC (AMD RX 9060 XT, 16 GB)"]
    I[Ingestão e conferência] --> A[Máscaras: fones, microfone, grampos]
    A --> F[Ajuste do corpo Anny + silhuetas]
    F --> T[Textura dos quadros]
    T --> L[Low-poly + UV + 30 ossos]
    L --> GLB[personagem.glb]
  end
  GLB --> ST[Studio: Ps2Personagem]
  ST --> PK[PACOTE.BIN v2: entrada 'personagem']
  PK --> PS2[Engine PS2: ps2sdk, VU1]
```

O fim do caminho **já existe**: um `.glb` com esqueleto em `assets/personagem/` vira o personagem do jogo
(`Ps2Personagem.cs` → `personagem_ia.c`, skin pela VU1, IK dos pés, LOD dos objetos). A especificação nova é o
começo (celular e PC) e a entrada do personagem no pacote.

## 2. O app Android

### 2.1 Módulos

| Módulo | Faz | Base (licença) |
|---|---|---|
| `audio` | Escolhe o fone Bluetooth ou o microfone de lapela como entrada e saída (`AudioManager.setCommunicationDevice`, Android 12+; SCO nos anteriores) | Android SDK |
| `voz` | Fala os comandos (o TTS do sistema; ou o Piper com uma voz de licença aberta) e entende as respostas ("pronto", "repetir", "parar") | `TextToSpeech` do Android; **Vosk** (Apache-2.0) offline em português (conferir a licença do modelo pt) |
| `camera` | Pré-visualização e gravação (vídeo 1080p30, selfies na resolução máxima) | CameraX (Apache-2.0) |
| `qualidade` | O quality gating em tempo real (2.3) | MediaPipe Pose Landmarker (Apache-2.0) + contas próprias |
| `ambiente` | Acha objetos que poluem a cena (cadeira, pessoa, móvel) | MediaPipe Object Detector com EfficientDet-Lite (Apache-2.0) |
| `segmentacao` | Modo 1 (só a pessoa) ou modo 2 (a cena junto) | MediaPipe Image Segmenter (selfie/multiclasse) |
| `esqueleto` | Os 33 pontos do MediaPipe por quadro, viram o JSON da seção 2.5 | MediaPipe Pose |
| `envio` | Servidor HTTP local no app; o PC baixa pelo Wi-Fi (2.6) | NanoHTTPD (BSD-3) ou Ktor (Apache-2.0) |

### 2.2 O roteiro guiado (máquina de estados)

Cada etapa só avança quando o gating aprova por 1,5 s seguidos. A voz só fala o próximo comando depois disso.

```mermaid
stateDiagram-v2
  [*] --> Preparar: "Encaixe o fone e diga pronto"
  Preparar --> Frente: STT "pronto"
  Frente --> PerfilDireito: gravou 6 s aprovados
  PerfilDireito --> PerfilEsquerdo: 6 s aprovados
  PerfilEsquerdo --> Costas: 6 s aprovados
  Costas --> Selfies: 6 s aprovados
  Selfies --> Conferir: 5 fotos aprovadas (frente, 3/4, perfis)
  Conferir --> [*]: manifesto pronto
  Frente --> Frente: reprovado -> a voz diz o motivo
```

```kotlin
// Esboço (não testado): o próximo comando só depois do gating aprovar
sealed class Etapa(val fala: String, val segundos: Int) {
    object Frente : Etapa("Fique de frente, braços um pouco abertos.", 6)
    object PerfilDireito : Etapa("Vire de lado, o ombro direito para mim.", 6)
    // ...
}

class Roteiro(private val voz: Voz, private val gate: QualityGate) {
    suspend fun executar(etapas: List<Etapa>) {
        for (e in etapas) {
            voz.falar(e.fala)
            var aprovadoDesde = 0L
            gate.resultados.collect { r ->                     // um resultado por quadro analisado
                if (!r.ok) { aprovadoDesde = 0; voz.avisar(r.motivo); return@collect }
                if (aprovadoDesde == 0L) aprovadoDesde = r.tempoMs
                if (r.tempoMs - aprovadoDesde >= 1500) gravar(e)  // 1,5 s seguidos aprovados
            }
        }
    }
}
```

### 2.3 O quality gating (as contas)

Rodando a cada quadro de análise (~15 por segundo, numa imagem reduzida a 480p):

| Critério | Conta | Reprova quando (valor inicial, ajustável) |
|---|---|---|
| Enquadramento | a caixa dos 33 pontos do MediaPipe | a cabeça ou os pés fora do quadro; a pessoa ocupa menos de 55% ou mais de 90% da altura |
| Distância | a altura da caixa em pixels | fora da faixa acima (diz "chegue mais perto" / "afaste") |
| Iluminação | o histograma do Y (luminância) | mais de 2% dos pixels em 250+ (estourado) ou a média abaixo de 60 (escuro) |
| Nitidez | a variância do laplaciano na região da pessoa | abaixo de um limiar medido no aparelho (cada câmera tem o seu) |
| Estabilidade | o giroscópio e o tremor dos pontos (desvio de 10 quadros) | o celular girando mais que ~2°/s ou os pontos tremendo mais que 1% da altura |
| Visibilidade | a confiança (`visibility`) dos pontos da etapa | um ponto da etapa abaixo de 0,6 |
| Ambiente | o detector de objetos | uma pessoa a mais, ou um móvel cobrindo a silhueta |

### 2.4 Modos de operação

- **Modo 1 (isolamento total):** a máscara do segmentador vai junto de cada quadro (PNG de 1 bit por quadro, ou o vídeo
  já com o fundo preto). O PC recebe só o sujeito.
- **Modo 2 (cena):** o vídeo vai inteiro; o PC usa o Depth-Anything V2 Small (Apache-2.0, já usado no terreno) para a
  profundidade e pode montar o cenário em volta.

### 2.5 O esqueleto em JSON

```json
{
  "versao": 1,
  "fonte": "mediapipe_pose_33",
  "fps": 15,
  "video": "frente.mp4",
  "quadros": [
    { "t": 0.066, "pontos": [[0.512, 0.201, -0.31, 0.99], [0.498, 0.188, -0.29, 0.98]] }
  ],
  "mundo": [
    { "t": 0.066, "pontos": [[0.01, -0.62, -0.08], [0.02, -0.65, -0.07]] }
  ]
}
```

Os `pontos` são (x, y normalizados, z relativo, visibilidade) na imagem. O `mundo` traz os pontos em metros, que o
MediaPipe dá, com a origem no quadril. São 33 por quadro, na ordem do MediaPipe.

### 2.6 O envio para o PC

O app sobe um servidor HTTP só na rede local, com um código de 6 dígitos que o Studio pede. O PC baixa o `manifesto.json`
(a lista dos arquivos com o SHA-256 de cada um), depois cada arquivo, e confere. Nada vai para a internet.

### 2.7 Pedido 2 (2026-10-14): o esqueleto de 32 pontos, o overlay em blocos e a instalação por cabo

O segundo pedido repete quase tudo das seções 2.1 a 2.6: o áudio Bluetooth ou de lapela, o gating, os 2 modos, o servidor
HTTP local e a ordem Frente → Perfil → Costas. O que entra de novo:

**a) A árvore de 32 pontos** (nomes no estilo dos sensores de profundidade). Ela sai dos 33 pontos do MediaPipe por conta,
sem modelo novo. O JSON passa a ter os dois: `"pontos"` com os 33 crus e `"esqueleto32"` com os 32.

| Índice | Ponto | De onde vem (índices do MediaPipe Pose) |
|---|---|---|
| 0 | PELVIS | meio dos quadris (23, 24) |
| 1, 2 | SPINE_NAVAL, SPINE_CHEST | 1/3 e 2/3 do caminho da pelvis ao NECK |
| 3 | NECK | meio dos ombros (11, 12) |
| 4, 11 | CLAVICLE_L/R | meio do caminho entre o NECK e cada ombro |
| 5–7, 12–14 | SHOULDER, ELBOW, WRIST | 11/12, 13/14, 15/16 |
| 8, 15 | HAND | meio do pulso e do indicador (15→19, 16→20) |
| 9, 16 | HANDTIP | indicador (19, 20) |
| 10, 17 | THUMB | polegar (21, 22) |
| 18–21, 22–25 | HIP, KNEE, ANKLE, FOOT | 23/24, 25/26, 27/28, 31/32 |
| 26 | HEAD | meio das orelhas (7, 8) |
| 27–31 | NOSE, EYE_L, EAR_L, EYE_R, EAR_R | 0, 2, 7, 5, 8 |

Cada ponto calculado recebe a menor visibilidade entre os pontos usados na conta. Os 30 ossos do personagem do PS2
continuam sendo os do Studio. Na fase B, o PC liga os 32 pontos a esses ossos.

**b) O overlay ao vivo em blocos coloridos:** por cima da câmera aparecem as linhas do esqueleto e uma caixa (um prisma)
por parte do corpo. Cada parte tem uma cor: a cabeça é amarela, e tronco, braços e pernas têm cores diferentes. O desenho
usa um `GLSurfaceView` (OpenGL ES 3.0) com uma só chamada de desenho por quadro (instancing das caixas). O overlay serve
para conferir a pose na hora e não vai para o arquivo.

**c) O close do rosto:** uma etapa a mais no fim do roteiro, para a textura do rosto na fase B. A câmera fica perto, o
rosto ocupa a maior parte do quadro, e o gating olha só os pontos 0 a 10 do MediaPipe.

**d) A instalação por cabo (sideload):** sem root e sem mexer no kernel.

1. Gerar o APK de depuração (`gradlew assembleDebug`), assinado com a chave de depuração do próprio SDK.
2. Ligar a "Depuração USB" nas opções do desenvolvedor do celular.
3. Instalar com `adb install -r app-debug.apk`.

O passo a passo vai para o manual quando a fase C existir.

**O que não muda:**

- A inferência fica no MediaPipe Tasks, que já roda em código nativo com aceleração na GPU do celular. Usar o TFLite
  direto em C++/NDK só se a medição no aparelho mostrar que ficou lento.
- Vulkan não entra: o OpenGL ES basta para o overlay.

### 2.8 Pedido 3 (2026-10-14): o estúdio de captura completo

O terceiro pedido repete a maior parte do que já está aqui e nos itens 31 a 35 da fila:

- o app com voz, o gating, os 2 modos, o envio pela rede e a árvore de 32 pontos;
- o recorte dos acessórios (SAM 2);
- o contêiner (o `PACOTE.BIN` v2);
- o skin na VU1 com 2 ossos por vértice;
- o LOD do personagem;
- o som na SPU2.

As correções da seção 0 continuam valendo: ps2sdk em vez de PSn00bSDK, float em vez de ponto fixo, e o `PACOTE.BIN`
em vez de um `.PAK` novo com a assinatura "PS2M". O que entra de novo, como item 36 da fila:

| Parte | O quê | Onde | Depende de |
|---|---|---|---|
| 36a | **A cor da textura:** a paleta por k-médias no espaço CIELAB (perto do que o olho vê) e o pontilhado Floyd–Steinberg (o erro espalhado nos vizinhos) como opção ao Bayer. Para PSMT8 e PSMT4 | o `IaPosProcesso.Pixelate` do Studio (hoje: corte na mediana + k-médias em RGB, Bayer 4×4) | nada: dá para fazer já |
| 36b | **O filtro 1€ (One-Euro)** nas curvas dos pontos e das rotações (quatérnios): tira o tremor da câmera sem atrasar o movimento rápido | C# no Studio (o pipeline do PC) | nada |
| 36c | **O pé travado no chão (foot locking):** quando o tornozelo ou o pé (20, 21, 24, 25) estão parados e perto do chão, a posição do pé fica presa e o joelho e o quadril são refeitos pelo IK de 2 ossos (sem "patinar no gelo"). E os limites das juntas (o cotovelo e o joelho não dobram para trás) | C# no Studio (o `ik.c` da engine já tem o IK de 2 ossos para conferir) | nada |
| 36d | **A malha base de PS2 (1.800 a 2.500 triângulos)**, com os laços nos ombros, cotovelos, joelhos, boca e olhos, deformada até a forma do usuário: o ICP não rígido com suavização laplaciana, ancorado nos 32 pontos e nos pontos da grade do rosto. A malha suja da IA nunca vai para o PS2 | Python no PC (fase B) | a malha base: tirar do Anny reduzido ou desenhar uma (decidir) |
| 36e | **A textura de estúdio:** tirar a luz da foto (delighting) e assar a oclusão de ambiente e as cavidades no Blender sem janela (`blender -b -P`), multiplicadas suavemente no albedo | Python + Blender (GPL, usado como ferramenta de fora, sem copiar código) | baixar o Blender (pedir) |
| 36f | **O LaMa** (Apache-2.0) para apagar da textura os fones, o microfone e os riscos da caneta: mais leve e feito para máscaras, no lugar do FLUX no inpainting | PyTorch na AMD (ROCm ou DirectML) | o download do modelo (~200 MB) |
| 36g | **A grade cirúrgica do rosto:** o quadriculado de caneta (1,5 a 2 cm) achado pelo OpenCV (`goodFeaturesToTrack` + as linhas ortogonais); as interseções (u, v) por quadro e o quanto elas se mexem nas expressões, para guiar o ajuste do rosto no 36d | OpenCV (Apache-2.0) no app (C++/NDK) ou no PC | a fase C (app) ou fotos de teste |
| 36h | **A câmera com as travas de fotogrametria (Camera2):** o vídeo com binning (1080p/4K a 60 quadros) e as fotos do rosto na resolução cheia do sensor. Ao entrar na pose: a exposição presa (`CONTROL_AE_LOCK`, obturador de no mínimo 1/250 s, ISO baixo), o branco preso (`CONTROL_AWB_LOCK`, a pele com o mesmo tom em todas as vistas) e o foco preso antes de cada foto | Kotlin (fase C) | o Android SDK; os 64 MP dependem do aparelho |
| 36i | **Os 4 sons de aviso:** (1) bipe duplo de 800 Hz: aprovado, começou a gravar; (2) metrônomo de 60 BPM durante o giro (para não girar rápido); (3) tom grave contínuo de 220 Hz: algo reprovou, a gravação pausa; (4) acorde de 3 notas subindo: etapa concluída. E os comandos de voz ("iniciar captura", "repetir pose", "modo isolamento") e o ditado do pedido de assets no fim | `ToneGenerator`/`AudioTrack` + Vosk (fase C) | a fase C |
| 36j | **A tela dividida estilo PrimeSense:** o vídeo com as linhas dos ossos e, ao lado, um 3D com fundo preto: esfera amarela na cabeça, prisma azul no tronco, cilindros vermelhos e verdes nos braços e pernas (amplia o 2.7b) | OpenGL ES 3.0 (fase C) | a fase C |
| 36k | **O roteiro de 10 estados** (ambiente → T-pose → frente → perfil direito → costas → perfil esquerdo → close do rosto → movimentos para a animação → ditado dos assets → empacotar e enviar), com os novos limites como valores iniciais ajustáveis. O ângulo do celular é 0° ± 1,5° pelo giroscópio; a distância é de 2,10 a 2,50 m, ou 0,65 m no rosto; as sombras e as luzes estouradas não podem passar de 5%; e todos os pontos precisam de confiança acima de 0,85. **A altura da câmera (1,15 a 1,25 m) não sai do giroscópio:** sai da altura da pessoa digitada no app e do tamanho dela no quadro, ou o app pede para medir o tripé | Kotlin (fase C) | a fase C |
| 36l | **A prévia ao vivo no PC:** os 32 pontos a 60 por segundo por WebSocket enquanto grava; o PC acha o celular sozinho (mDNS, `NsdManager`); no fim, o arquivo `.SKEL32` (a série dos 32 pontos), as fotos do rosto e o `.WAV` do ditado, conferidos pelo SHA-256 | Kotlin + Studio (fases C e D) | a fase C |
| 36m | **O ditado vira assets:** o Whisper (MIT) transcreve; as texturas saem pelo FLUX.1-schnell (já aprovado) e os sons pela esteira que já gera o `.VAG` | PC | o download do Whisper (pedir) |
| 36n | **Na engine:** o LOD do personagem pela distância do quadril (até 4 m o completo, com 2 ossos por vértice; de 4 a 10 m o médio, com 1 osso e sem os dedos e o rosto; mais longe, o simples), que detalha o item 31. E o descarte das faces de costas para a câmera na VU1 (hoje não há) | C e microcódigo VU1 | nada (vem com o item 31) |

**O que não entra (licença ou conflito):**

- o **YOLO-World**: GPL-3.0, e pela Ultralytics AGPL. O Grounding DINO (Apache-2.0) já faz isso;
- o **CLIFF**, o **SMPL-X** e o **ECON**: licenças só não comerciais. O Anny (Apache-2.0) já está no lugar;
- o **SDXL Lightning**: licença OpenRAIL++ com restrições de uso, e o FLUX.1-schnell (Apache-2.0) já está aprovado;
- o "contornar o Play Protect": a instalação é a normal por cabo (2.7d). O aviso do Play Protect para APK de fora da
  loja é do próprio Android, e quem aceita é o usuário;
- o `.PAK` "PS2M" com ponto fixo 16.16/4.12 e um esqueleto fixo de 32 ossos no jogo: o contêiner continua o `PACOTE.BIN`
  e a matemática continua em float (seção 0). O jogo usa até 30 ossos, o limite da paleta da VU1; o PC liga os 32 pontos
  a eles.

### 2.9 O manual do app (pedido 4, 2026-10-15)

Desde o item 57 (20/10/2026), o app abre na tela de escolha (🧍 Modelo 3D ou 🎬 Filme 3D) e cada modo tem o seu manual
curto, o passo a passo (lido pela voz) e o checklist, em texto próprio (`Modos.kt`); o PDF abaixo continua como o manual
técnico completo, mostrado depois do texto do modo. Ver [ANALISE_PEDIDO_57_APP_MODELO_E_FILME.md](ANALISE_PEDIDO_57_APP_MODELO_E_FILME.md).

O usuário mandou o **Manual Técnico do PS2Scan3D.apk** (PDF de 7 páginas e 12 capítulos), que fica em
`docs/ps2/manuais/`, e pediu duas coisas: que o manual vá **dentro do APK**, com as funções que ele descreve, e que a
engine o abra **como PDF**. A aba "📄 Manuais" do Studio do PS2 faz a segunda parte. A primeira vai com a fase C (o
app), como item 39 da fila.

**O que o manual traz de novo** (o resto já está nas seções 2.1 a 2.8):

| Parte | O quê |
|---|---|
| 39a | **O manual dentro do app:** o PDF nos `assets` do APK, aberto numa tela "Manual" pelo `PdfRenderer` do próprio Android (sem biblioteca de fora) |
| 39b | **A tela de captura com os 7 botões** (cap. 2): (1) a câmera: traseira, frontal ou webcam USB pelo OTG; (2) o modo 1 (isolar) ou 2 (cena); (3) o microfone Bluetooth ou de lapela, que grava a marca `Ignore_Audio_Gear=True` no arquivo; (4) a grade do rosto; (5) a varredura do ambiente; (6) iniciar a sessão (depois disso não se toca mais no celular); (7) o envio pelo Wi-Fi |
| 39c | **Os limites do gating do manual** (cap. 6) como valores iniciais: o corpo de 70% a 85% da altura, a média do brilho de 90 a 190, a nitidez (variância do laplaciano) acima de 120, os pontos com confiança acima de 0,85 e nenhum objeto em 1,20 m. Ficam ajustáveis, como os da seção 2.3 |
| 39d | **Os 5 sons do manual** (cap. 7), no lugar dos 4 do item 36i: (1) dois bipes de 880 Hz e a voz; (2) o metrônomo de 60 BPM; (3) o tom grave de 220 Hz; (4) o obturador triplo da foto do rosto; (5) o acorde que abre o ditado para a IA |
| 39e | **O giro guiado** (cap. 8): uma volta em 16 s, ~15° por batida; braços a 35°–45°; depois a Marca B (65 cm) com 4 expressões (neutro, sorriso, boca aberta em "A", sobrancelhas franzidas) |
| 39f | **Os gestos** (cap. 9): os clipes de parado (90 quadros a 30 por segundo, em laço) e de andar; as mãos afastadas do peito; a ação rápida feita a 70% da velocidade |
| 39g | **O diretor por voz** (cap. 10): a fala vira um `ai_manifest.json` (objeto 3D, música, som, textura) e o "encerrar sessão e compilar pacote" fecha a sessão |
| 39h | **A opção "Debug Wireframe Skin"** (cap. 12): manter a grade da caneta na textura, para conferir |
| 39i | **O checklist de pré-gravação** (anexo B) numa tela do app |

**O que o manual pede e não entra (como nas decisões de antes):**

- o **YOLOv8** e o **FastSAM**: AGPL (Ultralytics). O MediaPipe Object Detector e o SAM 2 (Apache-2.0) ficam no lugar;
- o **CLIFF** e o **SMPL-X**: licenças só não comerciais. O Anny (Apache-2.0) fica no lugar;
- o **MusicGen** e o **AudioGen**: os pesos são CC-BY-NC (não comerciais). As músicas seguem pelo MIDI e SoundFont da
  engine, e os sons pela esteira que já existe;
- o **ActionMesh** e o **MotionBERT**: conferir a licença dos pesos antes (ficam como pendentes); o filtro 1€ e o pé
  travado (36b e 36c) já cuidam do tremor e do "patinar";
- o **.PAK "PS2M"** com ponto fixo 16.16, o **esqueleto fixo de 32 ossos no jogo** e o **PSn00bSDK**: a engine segue com
  o `PACOTE.BIN`, o float e o ps2sdk (seção 0); o PC liga os 32 pontos aos até 30 ossos da paleta da VU1;
- o **`ps2_unpack.py --edit-blender`**: vira o botão "Editar no Blender" da aba Modelagem 3D (item 38), que abre o
  Blender instalado pelo usuário;
- o "**contornar o Play Protect**": é o aviso normal do Android para um APK de fora da loja, e quem aceita é o usuário
  (2.7d).

## 3. A IA no PC (16 GB de VRAM, placa AMD)

| Etapa | Modelo (licença) | Como roda na RX 9060 XT | VRAM |
|---|---|---|---|
| Achar fones, microfone, grampos | **Grounding DINO** (Apache-2.0) com as palavras "earbud, headphone, microphone, hair clip" | PyTorch ROCm (Windows) ou ONNX DirectML | ~1-2 GB |
| Recortar o que achou | **SAM 2** (Apache-2.0) | idem | ~1-3 GB |
| Recortar a pessoa (se o celular não mandou) | **BiRefNet** (MIT) | ONNX DirectML | ~1 GB |
| Apagar o acessório da imagem | inpainting com o **FLUX.1-schnell** (Apache-2.0, já no projeto, stable-diffusion.cpp/Vulkan) | Vulkan | ~6-8 GB |
| O corpo 3D | **Anny** (Apache-2.0; o corpo paramétrico da NAVER, de crianças a idosos, com o esqueleto do MakeHuman) ajustado aos pontos do esqueleto.json e às silhuetas das 4 vistas | PyTorch (ROCm) ou CPU (é uma otimização pequena) | <1 GB |
| Alternativa a decidir | **SAM 3D Body** (Meta) com o corpo MHR | PyTorch | ~4-8 GB |
| Textura | projeção dos quadros aprovados na malha, com a média ponderada pelo ângulo de cada vista; o rosto das selfies | código próprio (NumPy) | — |
| Low-poly e UV | o `MeshLod` próprio do Studio e um desdobramento por partes do corpo (as partes do Anny) | C# | — |
| Esqueleto do jogo | o do Anny, reduzido a **até 30 ossos** (o limite da paleta da VU1) e **2 ossos por vértice** (a regra do projeto) | C# | — |

O **SAM 3D Body** fica pendente: as fontes divergem sobre a licença do MHR (Apache-2.0 ou SAM License, com restrições
de uso). Ele entra só depois de ler a LICENSE oficial e de um aval.

**A remoção dos acessórios** acontece nas imagens, antes da reconstrução: o acessório é achado, recortado e apagado
(inpainting), e o corpo é ajustado. O Anny é um corpo paramétrico liso, então nenhuma protuberância do fone vira
geometria. A parte que pode sair errada é a **textura**: o inpainting pode deixar uma mancha onde estava o fone. Por isso
cada vista com acessório recortado perde peso na média da textura.

```python
# Esboço (não testado): a máscara dos acessórios de um quadro
ACESSORIOS = "earbud . headphone . lavalier microphone . hair clip ."

def mascara_acessorios(imagem, dino, sam):
    caixas = dino.detectar(imagem, ACESSORIOS, limiar_caixa=0.30, limiar_texto=0.25)
    sam.set_image(imagem)
    mascara = np.zeros(imagem.shape[:2], bool)
    for c in caixas:
        m, _, _ = sam.predict(box=c.xyxy, multimask_output=False)
        mascara |= cv2.dilate(m[0].astype(np.uint8), np.ones((7, 7), np.uint8)).astype(bool)  # folga de 3 px
    return mascara
```

## 4. O pacote único (o `PACOTE.BIN` versão 2)

O contêiner pedido **já existe** desde o item 8 da fila. Tem cabeçalho com assinatura, versão e diretório (a chave
FNV-1a do nome); cada entrada fica num setor de 2048 bytes, em LZ4 quando diminui, e as texturas PSMT4/PSMT8 vão
arrumadas para o GS a partir de 128x128. Falta um tipo de entrada para o personagem, que hoje vai dentro do ELF
(`personagem_ia.c`):

| Tipo | Entrada | Conteúdo (descomprimido) |
|---|---|---|
| 1 | objeto | já existe |
| 2 | som | já existe |
| **3** | **personagem** (novo) | cabeçalho (vértices, ossos, clipes, lado da textura, bits); posições, cores, S/T, os 2 ossos e os 2 pesos de cada vértice; as matrizes de cada osso por quadro (12 floats); a tabela dos clipes; o esqueleto do IK (pais, juntas, pernas, cabeça); a textura e a paleta |

```c
/* Esboço (não testado): a entrada "personagem" do PACOTE.BIN (tipo 3), lida pelo pacote.c */
typedef struct {
    char nome[32];
    u32 verts, ossos, clipes, quadros_total;
    u32 tex_lado, tex_bits, marcas, reservado;
    /* depois, alinhados a 16: pos[verts*3], cor[verts*3], st[verts*2], osso[verts*4], peso[verts*4],
     * mat[quadros_total*ossos*12], clipe[clipes] (nome, quadros, laco, inicio), pai[ossos], junta[ossos*3],
     * pernas[6], pe_ponto[6], cabeca, a textura e a paleta */
} PacotePersonagem;
```

## 5. A engine de PS2 (ps2sdk)

O que o pedido descreve, e onde está:

| Pedido | Na engine |
|---|---|
| Ler o contêiner, alocar no EE, mandar por DMA para as VUs | `pacote.c` (cada entrada do setor dela), `vu1.c` (lotes pela VIF1, buffer duplo da VU1) |
| Skinning em tempo real nas Vector Units | `VU1Motor_Skin` e `VU1Motor_SkinLuz` (`vu1.vsm`): até 30 ossos, 2 por vértice |
| LOD dinâmico contra o gargalo de preenchimento | `lod.c` nos objetos (3 níveis pelo tamanho na tela). **Falta no personagem** |
| Matrizes e cinemática | em **float** no EE e na VU1 (não em 16.16: seção 0); o IK dos pés e o olhar em `ik.c` (item 14) |

## 6. Fases e dificuldade

| Fase | Parte | Dificuldade | Risco |
|---|---|---|---|
| A | O tipo 3 do PACOTE.BIN (o personagem fora do ELF) + o LOD do personagem | M | baixo: o resto do caminho já existe e tem gate |
| B | O pipeline do PC (máscaras, Anny, textura, low-poly, 30 ossos), com vídeos gravados à mão | G | a qualidade da textura e do ajuste do Anny |
| C | O app Android (roteiro por voz, gating, segmentação, esqueleto, envio) | G | o Android SDK nesta máquina, o celular do usuário, o áudio Bluetooth de cada aparelho |
| D | Juntar: o Studio recebe do celular e gera o personagem | M | — |

A fase A pode ir primeiro, porque não depende do celular. A B pode ser testada com vídeos gravados à mão antes de o app
existir.

## 7. O que já existe e o que falta

| Peça | Situação |
|---|---|
| GLB com esqueleto → personagem do jogo, skin na VU1, 30 ossos, 2 por vértice | ✅ existe (`Ps2Personagem.cs`, `personagem.c`, `vu1.vsm`) |
| IK dos pés e "olhar para" | ✅ item 14 da fila (o esqueleto sai do Studio) |
| Contêiner com diretório, setores de 2048, LZ4, texturas do GS | ✅ `PACOTE.BIN` v2 |
| LOD dos objetos | ✅ `lod.c` |
| Profundidade de uma foto (Depth-Anything V2 Small) | ✅ no terreno |
| FLUX.1-schnell, Qwen, Kokoro, TripoSR na AMD | ✅ Produção IA |
| O personagem no pacote (tipo 3), o LOD do personagem | ❌ fase A (o personagem segue dentro do ELF; o LOD é o 36n) |
| Máscaras de acessório, malha base ajustada, textura das vistas, 25 ossos, clipes → `personagem.glb` | ✅ fase B, 2026-10-17 (`tools/captura_pc`, com o Anny, o LaMa e o Whisper: seções 9.1 e 9.5) |
| O app Android | ✅ fase C, 2026-10-17 (compila e tem testes; o teste no celular é do usuário: [CAPTURA_GUIA.md](CAPTURA_GUIA.md), seção 8) |
| O Studio recebe e gera o personagem, a prévia ao vivo | ✅ fase D, 2026-10-17 (a aba 📱 Captura) |

## 8. Para decidir (antes de qualquer código)

1. **A ordem das fases** (a recomendação é A, B, C, D).
2. ✅ **SAM 3D Body** (decidido em 2026-10-15, "implemente"): a LICENSE oficial do `facebookresearch/sam-3d-body`
   é a **SAM License** (atualizada em 19/11/2025). Ela concede o uso, a cópia, a distribuição e as obras derivadas, sem
   proibir o uso comercial. As exigências:
   - quem redistribuir os materiais SAM leva junto uma cópia da licença;
   - nada de engenharia reversa dos componentes;
   - nada de uso militar ou que fira o controle de exportação.

   O MHR (`facebookresearch/MHR`) é **Apache-2.0**. Os dois entram na fase B como alternativa ao Anny, com os avisos no
   `THIRD_PARTY_NOTICES` do pipeline do PC.
3. ✅ **A voz do app** (aval total de 2026-10-17): o TTS do sistema do Android (`VozSistema`, em português do Brasil). A
   interface `Voz` deixa trocar pelo Piper depois, se o usuário quiser (o Piper pede uma voz de licença aberta e um
   download).
4. ✅ **O Android SDK** já está instalado (conferido em 2026-10-15):
   - o SDK em `C:\Program Files (x86)\Android\android-sdk`: as plataformas 35 e 36, as build-tools 36.0.0, os
     cmdline-tools e o adb 36.0.0;
   - o Android Studio em `C:\Program Files\Android\Android Studio`, com o JDK 21.0.8.

   Sem o NDK: o app usa o MediaPipe Tasks, o CameraX e o Vosk como bibliotecas prontas (AAR), sem C++ próprio. O NDK
   só entra se o OpenCV da grade do rosto (36g) precisar.
5. ✅ **O modelo de português do Vosk:** o `vosk-model-small-pt-0.3` (31 MB, **Apache 2.0**, o leve para Android). O
   grande da FalaBrazil (1,6 GB) é GPLv3 e fica de fora.

## 9. A implementação (2026-10-17)

### 9.1 Fase B, o pipeline do PC (item 32 e 36d a 36g): `tools/captura_pc`

Código próprio em Python (NumPy, SciPy e Pillow; o OpenCV só para ler o `.mp4`). Roda no Python da AMD
(`tools/ia/rocm`, que tem tudo) ou no do sistema. Uso: `python -m captura_pc gerar <sessão> <saída.glb>`.

| Etapa | Como ficou | Onde | Prova |
|---|---|---|---|
| A sessão | Lê o manifesto, os dois `.SKEL32` (metros e imagem), o `tempos.json` (casa cada quadro do vídeo com os pontos dele), as máscaras `.msk`, a sala vazia e os vídeos | `sessao.py`, `mascara.py` | `test_captura_pc.py` (os bytes do `.msk` iguais aos do app) |
| A câmera de cada quadro | A câmera de perspectiva (a focal que o app manda) achada pelos pontos; o celular reto (o gating prende em ±1,5°) | `sessao.camera_perspectiva` | a câmera do sintético achada a 2,10 m e a 1,20 m (erro < 5 cm) |
| **A malha base** (36d) | 1.800 a 2.500 triângulos para qualquer altura, em 10 tubos com anéis extras nos cotovelos, joelhos, peito e queixo; UV num atlas (a frente no meio de cada parte), 2 ossos por vértice | `malha_base.py` | 2.416 a 2.480 triângulos de 1,20 m a 1,95 m |
| O ajuste pelas silhuetas | Cada ponto da malha anda até a borda da pessoa em cada vista da volta (o casco visual), pelo skin dos 32 pontos daquele quadro | `silhueta.py` | sintético: o erro médio contra o corpo verdadeiro cai de 1,60 para 1,02 cm |
| **O ICP não rígido** (36d) | A malha base deformada até uma malha alvo, com o laplaciano (a forma não amassa) e âncoras; a rigidez cai a cada rodada | `icp.py` (opção `--alvo malha.obj`; o alvo natural é o Anny ajustado) | sintético: 1,03 → 0,44 cm, o laplaciano médio 12,2 → 12,4 mm |
| A textura das vistas | O z-buffer de cada vista, o peso pelo ângulo, o ganho de cada vista igualado, o rosto pela foto neutra do close | `textura.py`, `raster.py` | as cores de cada parte do sintético certas (erro < 40 em 255) |
| **O delighting e a oclusão** (36e) | A sombra grossa dividida para fora dentro de cada parte; a oclusão de ambiente assada pelo Cycles do Blender 5.0 sem janela, multiplicada de leve | `textura.tirar_luz`, `blender_ao.py` | o Blender assa em ~3,5 s; a mão sem oclusão (> 0,85), o tronco mais escuro |
| **O apagar** (36f) | O fone e a lapela (as regiões do cap. 7: as orelhas e o peito; ou o DINO + SAM 2 quando baixados) e os riscos da caneta: o LaMa em ONNX se baixado, senão o OpenCV (Telea), senão a difusão própria | `inpaint.py`, `ia_modelos.py` | o fone do sintético some da textura; a grade some da foto |
| **A grade do rosto** (36g) | Os riscos pelo chapéu preto; as interseções pelos cantos de Shi-Tomasi (a conta do goodFeaturesToTrack); a grade (coluna, linha) pelos vizinhos; o deslocamento de cada interseção em cada expressão → `personagem_grade.json` | `grade.py` | 100% das interseções achadas, erro 1,2 px; o deslocamento do sorriso medido com folga de 4 px |
| Os 25 ossos e os clipes | Os ossos com os nomes que o Studio reconhece (`LeftUpLeg`, `LeftLeg`, `LeftFoot`, `Head`...: o IK dos pés liga sozinho); os clipes do `clipes.json` reamostrados a 30 quadros por segundo, o laço emendado, a saudação feita a 70% tocada na velocidade certa | `esqueleto.py`, `animacao.py`, `glb.py` | o C# lê o GLB pelo `Ps2Personagem` (abaixo) |

Medido: a sessão sintética de 24 vistas leva **~23 s** no Python da AMD (com o `.mp4` em 1080x1920 e o Blender) e ~31 s
no Python do sistema. O que **não** foi feito, com o motivo, está nas DT-131 a DT-139 e na DT-144 (o corpo Anny).

**19/10 (DT-136, DT-138, DT-139):** as expressões do close viram alvos de morph do `personagem.glb` (`expressoes.py`: o
deslocamento da grade em pixels vira metros pela profundidade da própria malha na câmera da foto neutra); a foto do close
é casada com a análise pela etiqueta EXIF do giro e pela proporção (`sessao.recorte_da_foto`), não por suposição; e o Anny
posto na pose da pessoa é o alvo do ICP nos pés e nos sovacos (`corpo_anny.corrigir_pelo_anny`). Os números estão nas
DT-136, DT-138 e DT-139.

### 9.2 Fase C, o app (itens 33, 35, 36h a 36l e 39): `tools/ps2_captura_android`

| Item | Como ficou |
|---|---|
| 33 / 35 | O roteiro por voz (o TTS do sistema), o gating com o MediaPipe, a segmentação do modo 1 (o `selfie_segmenter` grava o `.msk` a cada quadro), os 2 modos, os 32 pontos dos 33 do MediaPipe, o overlay e os blocos em GLES 3.0, o close do rosto, o envio por HTTP com código e o mDNS, a instalação por cabo (`instalar_no_celular.sh`) |
| 36h | As travas da Camera2 (exposição em 1/250 s, branco preso, foco antes de cada foto) e o **mesmo recorte 9:16** para o vídeo, a análise e a foto (o `ViewPort`), para os pontos casarem com os pixels |
| 36i / 39d | Os 5 sons do manual (o metrônomo agora bate **uma vez por segundo**: antes tocava a cada quadro) e os comandos de voz pelo Vosk |
| 36j | A tela dividida estilo PrimeSense (já existia, mantida) |
| 36k | O roteiro de 10 estados; a T-pose confere a **altura da lente** (pela altura da pessoa e os pés no quadro, não pelo giroscópio) e os braços (75°–105°); o giro, os braços a 35°–45° |
| 36l | A **prévia ao vivo** por UDP desde que a câmera liga (sem o IP do PC, para a rede toda); no fim, os dois `.SKEL32`, o `tempos.json`, as fotos e o `.WAV` com o SHA-256. A taxa é a da análise (~15 quadros por segundo), não 60: o MediaPipe no celular não passa disso |
| 36m / 39g | O **diretor por voz**: o ditado vira o `ai_manifest.json` (o objeto 3D, a música, o som, a textura; os números por extenso do Vosk lidos) |
| 39a | O manual em PDF dentro do APK (o `PdfRenderer`) |
| 39b | Os 7 botões: a câmera traseira, frontal ou **webcam USB pelo OTG**; o modo; o microfone com a marca `Ignore_Audio_Gear`; a grade; o scan do ambiente (agora guarda o `fundo.jpg` e fala os objetos achados); iniciar; o Wi-Fi |
| 39c | Os limites do manual como valores iniciais (`Limites`) |
| 39e | O giro de 16 s e as 4 expressões, **cada uma com a fala dela** e uma foto |
| 39f | Os 3 gestos com as marcas dos clipes (`clipes.json`): o parado (3 s), o andar (4 s) e a saudação (3 s, a 70%); uma pausa recomeça o gesto inteiro |
| 39h | O botão DEBUG GRADE (a marca `Debug_Wireframe_Skin`: o PC mantém a grade na textura) |
| 39i | A tela do checklist (os 7 itens do anexo B), guardada no celular |

**O aparelho de referência** (o celular do usuário, 2026-10-17): Samsung Galaxy A52s 5G (Snapdragon 778G, arm64; o
Android 11 de fábrica, com atualização até o 14), câmera traseira de 64 MP e frontal de 32 MP, vídeo até 4K a 30
quadros/s nas duas, ARCore certificado. O APK serve para ele: o `minSdk` é 26 (Android 8), o `targetSdk` 35, só o
código arm64-v8a; o vídeo é pedido em 1080p (`Quality.FHD`), que ele faz a 30 quadros/s; a traseira e a frontal pelo
CameraX (Camera2 por baixo). O que só o aparelho diz (DT-134 e DT-138): se a foto do close sai nos 64 MP (muitos Samsung
só entregam o sensor inteiro ao app da própria marca; pelo Camera2 costuma vir 12 a 16 MP, o modo com os pixels juntos) e
qual nitidez o gating precisa (o limite 120 do manual é o valor inicial). O ARCore é usado só no modo 🎬 Filme 3D (seção 9.7).

Prova: `sh tools/ps2_captura_android/compilar.sh` → **17 testes de unidade aprovados** e o APK gerado (o roteiro, o gating
com a lente e os braços, os gestos com a pausa, as 4 fotos, o metrônomo, os bytes do `.msk`, o diretor por voz, a sessão
com os tempos e os clipes, o pacote da prévia, o checklist). A câmera, o áudio e a rede só dá para provar no celular do
usuário ([CAPTURA_GUIA.md](CAPTURA_GUIA.md), seção 8).

### 9.3 Fase D, o Studio (item 34): a aba 📱 Captura

`src/Ps1Engine.Core/Ps2/Captura/CapturaPc.cs`: **🧍 Gerar personagem** (`CapturaPersonagem`: o pipeline, conferido pelo
leitor do jogo; os `.glb` antigos guardados em `assets/personagem_antigo`), **🔎 Achar o celular** (`DescobertaCelular`,
o mDNS em código próprio), **📡 Prévia ao vivo** (`ReceptorPrevia` e o `PreviaEsqueletoControl`) e **🎙 Gerar os pedidos
da voz** (`DiretorIa`: a Produção IA, a imagem, os efeitos e a música que já existem). O `Recebimento` agora guarda o
manifesto como o app mandou (antes perdia os campos novos). Prova: `Ps2CapturaPcTests` e `Ps2CapturaStudioTests` no gate
`ps2`, entre eles o caminho inteiro: a sessão sintética → o pipeline → o personagem com 25 ossos, o IK das 2 pernas, a
cabeça, os clipes "parado" e "andar", a textura e 1,70 m no jogo.

**Os gates (2026-10-17, rodados sozinhos, com a trava dos emuladores):** `ps2` APROVADO (142 testes .NET do PS2, 0 falhas; as rodadas no Play!, no PCSX2 e pela ISO), `pytools` APROVADO (62 testes), `docs` e `auditoria` APROVADOS; o app: 20 testes de unidade e o APK.

### 9.4 As decisões de licença

| Peça | Decisão |
|---|---|
| SAM 3D Body | A LICENSE oficial (SAM License, 19/11/2025) **permite** o uso comercial (não proíbe; pede a cópia da licença junto, proíbe uso militar e engenharia reversa). Não entrou porque os pesos são liberados por um pedido de acesso no Hugging Face na conta do usuário (DT-135) |
| Anny | Apache-2.0 (o código) e CC0 (as malhas do MakeHuman); a topologia "smplx" dele é não comercial e **nunca** é usada. Baixado com o aval (`tools/ia_workers/instalar_captura.sh`, SHA-256 conferido) e ligado: seção 9.5 |
| Vosk pt pequeno | Apache-2.0 (já no APK) |
| LaMa (Carve/LaMa-ONNX) | Apache-2.0; as fotos do treino (Places365) têm termos de pesquisa: o usuário aprovou o download em 17/10 |
| Grounding DINO tiny, SAM 2.1 small, Whisper small | Apache-2.0. Baixados com o aval em 17/10 (o Whisper small, a escolha do usuário) |
| Blender | GPL, usado como programa de fora (`blender -b -P`), sem copiar código |

Os avisos de terceiros do pipeline: [../../tools/captura_pc/AVISOS_DE_TERCEIROS.md](../../tools/captura_pc/AVISOS_DE_TERCEIROS.md).

### 9.5 As IAs baixadas (2026-10-17)

Instaladas por `sh tools/ia_workers/instalar_captura.sh` (os repositórios presos no commit e o SHA-256 de cada arquivo grande conferido).
Medidas na CPU (a placa ficou com a sessão dos humanos por IA), com os gates de outras sessões rodando ao mesmo tempo:

| IA | Onde | Resultado |
|---|---|---|
| Anny | `corpo_anny.py`, a prova `python -m captura_pc.provar_anny` | Com um corpo de gente como verdade (o Anny com outro fenótipo), o erro médio cai de **1,28 para 1,16 cm** e todas as 10 partes melhoram (o tronco 1,47 → 1,22 cm). O ajuste: ~51 s; o 1º uso monta o cache do Anny em ~96 s. No corpo de elipsoides do teste do `pytools` ele piora um pouco (1,02 → 1,19 cm), o que é o esperado: aquele corpo não tem forma de gente |
| Grounding DINO + SAM 2 | `ia_modelos.py` | Roda (a imagem cortada na cabeça e no peito; a máscara presa perto das orelhas e do peito), mas na CPU levou de 70 a 270 s por vista: o pipeline só usa com a placa de vídeo. Falta a medida na placa e numa foto de verdade com fone (DT-131) |
| LaMa | `inpaint.py` | Apagou 100% dos pixels da caneta na foto do rosto do sintético, ~37 s por foto |
| Whisper small | `ditado.py` | Um ditado de 23 s falado pelo Kokoro em português: o texto certo em ~100 s e os 4 pedidos certos. Achou um defeito no leitor dos números ("250 e 6x250 e 6"), corrigido nos dois leitores |

### 9.6 A pose ao vivo no jogo do PS2 (2026-10-17, a opção 1 da [ANALISE_CAPTURA_AO_VIVO.md](ANALISE_CAPTURA_AO_VIVO.md))

O botão **🎮 Pose no jogo** da aba 📱 Captura leva os 32 pontos da prévia para os ossos do personagem do jogo pelo
`host:pose_ao_vivo.bin` (`Ps2PoseAoVivo` no Studio, `pose_ao_vivo.c` na engine, só nos builds de teste). O uso está no
[CAPTURA_GUIA.md](CAPTURA_GUIA.md), seção 6.0; as provas são o autoteste `POSEVIVO` e o percurso do FPS do gate `ps2`
com o arquivo no `host:`; o que falta medir com o celular está na DT-142.

### 9.7 O modo 🎬 Filme 3D do app (item 54b, 2026-10-18)

Pedido e correções em [ANALISE_PEDIDO_54_FILME_3D.md](ANALISE_PEDIDO_54_FILME_3D.md). O botão **🎬 FILME 3D** da tela
de captura abre o `Filme3dActivity` (`tools/ps2_captura_android/app/src/main/java/br/ps2engine/captura/Filme3dActivity.kt`):

| Parte | Como ficou |
|---|---|
| As 3 IAs no mesmo quadro | O Pose Landmarker (os 32 pontos), o **Face Landmarker** (as 52 categorias: a `_neutral` e as 51 do ARKit, sem a `tongueOut`) e o **Hand Landmarker** (21 pontos por mão) rodam na mesma imagem e no mesmo tempo (`AnaliseFilme`) |
| As feições | Pelo **nome** da categoria (`Feicoes52.porNome`); a que não veio fica NaN (sem medida), não 0 |
| O olhar | Pela íris (os pontos 468 e 473 da malha de 478): a posição entre os cantos e entre as pálpebras, em frações (`OlharIris`) |
| As mãos | O lado pelo pulso do corpo na mesma imagem (`MaosPeloPulso`), não pelo rótulo do MediaPipe (que supõe a imagem espelhada da frontal) |
| A câmera virtual | O **ARCore 1.56.0** (Apache-2.0) na câmera traseira: a pose do celular (posição e giro, em metros) em cada quadro, e a lente (fx, fy, cx, cy) na tomada. Sem o ARCore, o CameraX da captura e a câmera parada |
| O relógio | O áudio gravado a 48.000 Hz (a taxa que o `AudioRecord` aceitou) direto para o `.wav`; cada quadro leva a amostra do áudio em que caiu, pelo `getTimestamp` no mesmo relógio do sensor da câmera (o boottime, quando o sensor usa o REALTIME) |
| O pacote | Uma tomada = um `.psmov3d` em little-endian com versão (`GravadorPsmov3d`, formato no `Filme3d.kt` e no `Psmov3d.cs`); o `.wav` entra no bloco "AUDI" copiado aos pedaços de 64 KB |
| Várias tomadas | Gravar, parar e gravar de novo: `tomadas/tomada_01.psmov3d`, `tomada_02`... na pasta da sessão |
| O envio | O mesmo servidor do app e o `Recebimento` do Studio (o código de 6 dígitos e o SHA-256; o manifesto com o modo 3 e o esqueleto vazio). O Studio abre cada tomada e confere a taxa do áudio embutido (`Recebimento.ConferirMidia`) |
| A prévia | A imagem da análise com as linhas dos ossos e o que foi achado (corpo, rosto, mãos, câmera); o corpo também vai ao vivo para o Studio pela rede |

Os modelos (`sh tools/ps2_captura_android/baixar_modelos.sh`, o SHA-256 no `modelos.sha256`): o `face_landmarker.task`
(3.758.596 bytes) e o `hand_landmarker.task` (7.819.105 bytes), do endereço oficial do Google, baixados com o aval de
17/10. Prova: `sh tools/ps2_captura_android/compilar.sh` → **27 testes de unidade aprovados** (7 do Filme 3D: as
feições pelo nome, o olhar, as mãos pelo pulso, o relógio pela taxa real, o YUV, o `.psmov3d` e o arquivo de exemplo
igual ao que o Studio lê) e o APK; no Studio, `Ps2Filme3dTests` (o arquivo gravado pelo app, a big-endian recusada, as
feições pelo nome da tabela, o recebimento). O que só o aparelho prova: [CAPTURA_GUIA.md](CAPTURA_GUIA.md), seção 8.1, e a
DT-227.

## Fontes (lidas em 2026-10-14 e 2026-10-15)

- Os modelos do Vosk e as licenças de cada um: [alphacephei.com/vosk/models](https://alphacephei.com/vosk/models)

- Anny, o corpo paramétrico da NAVER (Apache-2.0): [blog da NAVER LABS Europe](https://europe.naverlabs.com/blog/anny-a-free-to-use-3d-human-parametric-model-for-all-ages/), [artigo no arXiv](https://arxiv.org/abs/2511.03589v1)
- SAM 3D Body (SAM License, lida em 2026-10-15: [LICENSE](https://github.com/facebookresearch/sam-3d-body/blob/main/LICENSE)) e o MHR (Apache-2.0: [LICENSE](https://github.com/facebookresearch/MHR/blob/main/LICENSE)); antes: [resumo](https://mer.vin/2026/06/sam-3d-body-promptable-full-body-3d-mesh-from-one-image-cvpr-2026-mhr/), [ComfyUI Wiki](https://comfyui-wiki.com/en/models/sam/sam-3d-body)
- PyTorch da AMD no Windows com a RX 9060 XT: [notas da AMD (7.2)](https://www.amd.com/en/resources/support-articles/release-notes/RN-AMDGPU-WINDOWS-PYTORCH-7-2.html), [matriz do ROCm no Windows](https://rocm.docs.amd.com/projects/radeon-ryzen/en/latest/docs/compatibility/compatibilityrad/windows/windows_compatibility.html)
- UniRig (auto-rig, MIT, pesos com termos próprios): [Hugging Face](https://huggingface.co/VAST-AI/UniRig/tree/main)
- TRELLIS (MIT, mas o nvdiffrast é não comercial e precisa de CUDA): [issue no GitHub](https://github.com/microsoft/TRELLIS/issues/298)
- Ultralytics (AGPL-3.0 ou paga): [licença](https://www.ultralytics.com/license); MediaPipe Pose no Android: [guia do Google](https://developers.google.com/edge/mediapipe/solutions/vision/pose_landmarker/android)
- BiRefNet (MIT): [ComfyUI](https://docs.comfy.org/tutorials/utility/remove-background-birefnet); Vosk (Apache-2.0): [LinuxLinks](https://www.linuxlinks.com/vosk-offline-speech-recognition-toolkit/)
