# Análise: a captura ao vivo (o jogo do PS2, o PS1 e o celular como câmera do FreeMoCap) — 2026-10-17

Pedido do usuário: analisar as 3 opções de levar o movimento do celular **ao vivo** (enquanto grava) e recomendar. Hoje o
único caminho ao vivo é a prévia do esqueleto na aba 📱 Captura do Studio do PS2 (`ReceptorPrevia`, ~15 quadros por
segundo, a taxa da análise do MediaPipe no celular). Pela regra 1 do `CLAUDE.md`, isto é a análise; o código espera o aval.

## 1. O personagem ao vivo dentro do jogo do PS2 (no emulador ou no console)

**Como seria:** o Studio já recebe os 32 pontos pela rede. Ele faria a mesma conta do pipeline (os 32 pontos → as
rotações dos 25 ossos, `tools/captura_pc/esqueleto.py`, levada para o C#) e gravaria a pose num arquivo pequeno na pasta do
jogo (`host:pose_ao_vivo.bin`, ~1 KB, com um número de sequência). A engine, num **modo ao vivo dos builds de teste**, lê
esse arquivo a cada 2 ou 4 quadros e põe a pose nos ossos do personagem no lugar do clipe. O caminho `host:` já existe e
funciona no Play!, no PCSX2 e no console pelo ps2link (a recarga do script pelo L3 + R3, `Script_Recarregar`).

| Pergunta | Resposta |
|---|---|
| Vale a pena? | **Sim.** Você vê o seu movimento no personagem do jogo, com a luz, a câmera e o chão do jogo, antes de gravar a sessão inteira; serve para ajustar a pose e testar a animação no próprio console |
| Já existe? | Em parte: a prévia no Studio, o `host:` e a recarga do script; o esqueleto dos 25 ossos (o mesmo do `personagem.glb` que o pipeline gera, então os ossos batem um a um) |
| Quebra algo? | Não, se ficar só nos builds de teste (como o FPS na tela) e desligado por padrão |
| Dificuldade | **M** |
| Riscos | Ler o `host:` custa tempo do EE (o gate do FPS mede: tem de continuar a 58 fps ou mais); o atraso total fica em uns 0,2 a 0,4 s; o movimento chega a ~15 por segundo (a engine interpola até 60) |

## 2. O personagem ao vivo no PS1 (no DuckStation)

**Como seria:** o depurador do PS1 já escreve na memória do jogo pelo servidor GDB do DuckStation (`tools/ps1debug/gdb.py`,
`escrever`). O Studio escreveria a pose num pedaço fixo da RAM a cada atualização e o `character.c` leria de lá.

| Pergunta | Resposta |
|---|---|
| Vale a pena? | **Pouco por agora.** O personagem do PS1 não tem o esqueleto de 25 ossos: são as peças do personagem pronto (cabeça, tronco, braços, pernas, ~10 a 15 peças, `CharacterRig`), então os 32 pontos teriam de ser ligados a outro conjunto de ossos e a pose perde detalhe |
| Já existe? | O GDB e a escrita na memória (o depurador); o PS1 não tem a aba Captura (a regra de não misturar PS1 e PS2: seria uma aba própria na janela do PS1, com os testes do PS1) |
| Quebra algo? | Cada escrita pelo GDB para o emulador por um instante; a 15 por segundo, o jogo engasga um pouco. Só no modo de teste |
| Dificuldade | **G** |
| Riscos | O mapa das peças do PS1; o engasgo do GDB; e o item 54 (o Filme 3D) já prevê a pose do PS1 em Q12 com a mandíbula e os olhos: melhor fazer junto dele |

## 3. O celular como câmera do FreeMoCap ao vivo

**Como seria:** o FreeMoCap 2.0 tem um modo ao vivo (`/freemocap/realtime/apply`), mas só com as câmeras que ele mesmo
abre: ele procura as câmeras do Windows pelo OpenCV (`/skellycam/camera/detect`). O celular só entra se aparecer para o
Windows como uma **webcam**.

| Caminho | Situação |
|---|---|
| O modo "webcam USB" do próprio Android | O Android 14 trouxe o celular como webcam pelo cabo, mas cada fabricante liga ou não; **no A52s precisa conferir** (Configurações → Conexões → USB, ou a notificação do cabo: se aparecer "Webcam", funciona sem nenhum código nosso) |
| Um app de webcam de terceiros (DroidCam, Iriun) | Instalam um driver de câmera virtual no Windows; são gratuitos, mas de código fechado: decisão do usuário. Sem código nosso |
| O nosso app virar webcam | Precisaria de um driver de câmera virtual no Windows (código de sistema, assinatura de driver): **muito grande e arriscado**. Não recomendado |

| Pergunta | Resposta |
|---|---|
| Vale a pena? | **Só com 2 ou mais câmeras.** Com o celular sozinho, o FreeMoCap ao vivo dá o mesmo que o MediaPipe do celular, sem profundidade (conferido em 17/10) |
| Dificuldade | Nenhuma (os caminhos prontos) ou **G+** (o driver próprio) |
| Riscos | O app de captura e a webcam não rodam juntos no celular (a câmera é de um app por vez) |

## 4. Recomendação

1. **Fazer a opção 1 (o PS2 ao vivo).** É a de mais valor: você se vê no personagem dentro do jogo, no emulador e no
   console, com os mesmos 25 ossos do personagem gerado. Dificuldade M, só nos builds de teste, provada pelo gate `ps2`
   (um autoteste que lê uma pose gravada e confere os ossos, e o percurso do FPS continuando a 58 fps ou mais).
2. **A opção 3 sem código:** conferir se o A52s tem o modo webcam pelo cabo. Se tiver, o FreeMoCap já usa o celular como
   uma das câmeras, junto das webcams (o ganho real é com várias). Eu escrevo o passo a passo no guia.
3. **A opção 2 (o PS1) fica para junto do item 54**, que já vai criar a pose do PS1 em Q12; fazer agora seria refazer depois.

## 5. Feito: a opção 1 (aval de 2026-10-17)

| Parte | Onde |
|---|---|
| Os 32 pontos → as matrizes dos ossos (a conta do `esqueleto.py`: o quadril, o peito e a cabeça pela base; o resto pelo menor giro a partir do pai; o comprimento dos ossos é o do personagem; os pés na altura de repouso) | `src/Ps1Engine.Core/Ps2/Captura/Ps2PoseAoVivo.cs` (os ossos pelo nome: os 25 da captura, os do Mixamo e os do personagem pronto; os lados conferidos pela posição) |
| A pose de repouso no espaço do jogo (a mesma conta dos clipes) | `Ps2Personagem.Repouso` |
| O botão **🎮 Pose no jogo** (liga a prévia; grava no máximo 20 por segundo pelo temporário e a troca; desligar apaga) | aba 🧱 Modelos 3D → 📱 Captura (`Ps2ProjetoViewModel.PoseNoJogo`) |
| O leitor no jogo (só com `PS2_FPS`, os builds de teste): procura 1 vez por segundo, com o arquivo lê a cada 4 quadros, mistura metade por quadro, volta aos clipes sem o arquivo ou parado há 3 s; o IK dos pés continua depois | `engines/ps2/modelo3d/src/pose_ao_vivo.c` e `personagem.c` (`Personagem_Animar`) |
| As provas | o autoteste `POSEVIVO` (o leitor, a leitura medida contra 1/4 de quadro e, com o Soldado da rodada 480p, o personagem seguindo a pose); o percurso do Farol roda com um `pose_ao_vivo.bin` no `host:` (o FPS medido inclui a leitura); `Ps2PoseAoVivoTests` e o personagem da sessão sintética com os 25 ossos achados |
