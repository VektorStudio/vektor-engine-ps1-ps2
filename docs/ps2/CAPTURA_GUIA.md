# Guia da captura: do celular ao personagem do PS2

Este guia explica, passo a passo, como usar o ecossistema de captura (a especificação está em
[ECOSSISTEMA_CAPTURA.md](ECOSSISTEMA_CAPTURA.md)): o app **PS2Scan3D** grava você no celular, o Studio recebe a sessão
pela rede de casa e o pipeline do PC transforma tudo no `personagem.glb` do jogo de PS2.

## 1. Compilar o app (no PC)

```
sh tools/ps2_captura_android/compilar.sh
```

O script roda os testes de unidade do app e gera o APK em `tools/ps2_captura_android/app/build/outputs/apk/debug/app-debug.apk`
(uns 77 MB: o manual em PDF, os modelos do MediaPipe e o modelo de voz em português vão dentro). Nada é baixado: ele usa o
JDK 21 que já está em `C:\Program Files\Android\openjdk\jdk-21.0.8`, o Gradle 8.10.2 da pasta `tools/android` do
repositório principal e o cache do Gradle. Se faltarem os modelos, rode antes `sh tools/ps2_captura_android/baixar_modelos.sh`
(ele confere o SHA-256 de cada um contra o `modelos.sha256`).

## 2. Instalar no celular pelo cabo (sem root)

1. No celular: **Configurações → Sobre o telefone** → toque **7 vezes** em "Número da versão". Aparecem as opções do
   desenvolvedor.
2. Em **Configurações → Sistema → Opções do desenvolvedor**, ligue a **Depuração USB**.
3. Ligue o cabo USB no PC. O celular pergunta se confia neste computador: toque em **Permitir**.
4. No PC:

```
sh tools/ps2_captura_android/instalar_no_celular.sh
```

O script mostra o celular na lista do `adb` e instala com `adb install -r`. Se o celular avisar que o app não é da loja
(o Play Protect), toque em "Mais detalhes" e em "Instalar mesmo assim": é o aviso normal do Android para um APK de fora da
loja, e quem decide é você.

5. Na primeira vez que abrir o app, aceite a **câmera**, o **microfone** e os **dispositivos por perto** (o fone
   Bluetooth).

## 2b. A abertura: 🧍 Modelo 3D ou 🎬 Filme 3D (item 57)

Ao abrir, o app mostra dois botões grandes:

- **🧍 Modelo 3D**: fotos e vídeo de todos os lados da pessoa, para o PC fazer o 3D exato dela. A tela do modo mostra os
  dois jeitos, cada um com o passo a passo, o checklist e o manual: o **jeito 1** (outra pessoa anda em volta com o
  celular, seção 4b) e o **jeito 2** (o celular no tripé e a pessoa girando, seções 3 a 5).
- **🎬 Filme 3D**: as falas e os movimentos (seção 8.1); no PC, o personagem faz o mesmo na aba 🎬 Filme 3D.

A voz lê o passo a passo ao abrir a tela do modo (e de novo no botão 🔊 OUVIR O PASSO A PASSO). O pacote leva o modo no
manifesto, e o Studio manda cada um para o lugar certo sozinho (seção 6).

## 3. Antes de gravar (o jeito 2, o tripé)

Toque em **CHECKLIST** no app e confira os 7 itens (os mesmos do anexo B do manual): a grade de caneta no rosto (se for
usar), a roupa justa e fosca, o tripé entre 1,15 m e 1,25 m e reto, a fita no chão (marca A a 2,20 m, marca B a 0,65 m),
o fone ou a lapela ligados, os móveis longe e o modo 1. O app avisa pela voz se o checklist não estiver completo.

## 4. A tela do jeito 2 (os 7 botões)

| Botão | O que faz |
|---|---|
| 1 CAM | Troca a câmera: traseira, frontal ou a webcam USB pelo cabo OTG (se não achar a webcam, volta para a traseira e avisa) |
| 2 MODO | Modo 1 (isolar: o app grava o recorte da pessoa em cada quadro) ou modo 2 (cena: o vídeo inteiro; o PC recorta pela foto da sala vazia) |
| 3 MIC | Mostra o microfone em uso e liga a marca `Ignore_Audio_Gear` (o PC apaga o fone e a lapela da textura). AUTO liga sozinho quando há fone ou lapela |
| 4 GRADE | Avisa o PC que o rosto tem a grade de caneta (o PC mede a grade e apaga os riscos da textura) |
| 5 SCAN AMBIENTE | Com a sala vazia: guarda a foto do fundo e procura cadeira, sofá, mesa, mochila, TV ou outra pessoa |
| 6 INICIAR SESSÃO | Começa. Daqui em diante você não toca mais no celular: a voz guia e o "gating" decide |
| 7 WI-FI | No fim: abre o envio pela rede e mostra o IP e um código de 6 dígitos |

Os outros: **MANUAL** (o PDF do manual dentro do app), **CHECKLIST**, **DEBUG GRADE** (mantém a grade de caneta na
textura, para conferir), **TELA** (vídeo e 3D, só vídeo ou só 3D), o campo da sua **altura** (a conta da distância e da
altura da lente usa ela), o **IP do PC** e **PRÉVIA NO PC**.

## 4b. O jeito 1: alguém anda em volta com o celular (item 57)

A pessoa fica parada no meio da sala em pose A (os braços a 40° do corpo) do começo ao fim. Quem fotografa:

1. Fica a uns 1,5 m, **de frente**, com o celular na altura do peito, a pessoa no meio da tela, e toca em **▶ COMEÇAR**.
   O app prende a exposição e o branco (as travas: a pele com o mesmo tom em todas as fotos) e marca o centro da pessoa.
2. Anda devagar para a **direita** em volta dela. O app tira as fotos sozinho (o som do obturador) quando a fatia de 10°
   ainda falta, a pessoa está no meio da tela, a distância está entre 1 e 2,5 m e a imagem está nítida. A voz diz o que
   corrigir ("aponte para a pessoa", "mais devagar", "chegue mais perto") e quantas fotos faltam.
3. São **3 voltas**: na altura do peito, com o celular na altura dos joelhos e com o braço esticado acima da cabeça
   apontando para baixo. A voz avisa a troca. A linha amarela mostra a cobertura de cada volta (33 de 36 fatias fecham a
   volta: umas 99 fotos ao todo).
4. No fim, **🎥 VOLTA DO VÍDEO** (mais uma volta gravando em 1080p) e **✔ TERMINAR E MANDAR** (o IP e o código, como no
   botão 7) ou **ZIP: QUICK SHARE / BT**.

Com o ARCore, cada foto leva a posição exata do celular e a profundidade: o PC usa isso para pôr a malha em metros e de
pé. Sem o ARCore, o app guia pela bússola e o PC usa a altura digitada para a escala. O botão **ARCORE** escolhe o jeito
antes de começar: COMPARTILHADA (com as travas, o melhor) ou NORMAL (sem as travas); se a compartilhada não abrir no seu
celular, o app troca sozinho e avisa.

## 5. A sessão do jeito 2 (10 etapas, guiadas pela voz)

O app só grava quando tudo está certo por 1,5 s seguidos (o "gating"): a distância, a altura da lente, a inclinação do
celular, a luz, a nitidez, a confiança dos pontos, os braços e nenhum objeto perto. Se algo sair do lugar, toca o **tom
grave** e a voz diz o que corrigir; a gravação daquela etapa espera e recomeça.

1. **Ambiente** (o botão 5 já fez).
2. **T-pose** na marca A: braços abertos (75° a 105°). Aqui o app confere a altura da lente (1,15 a 1,25 m).
3. a 6. **O giro**: de frente, perfil direito, costas, perfil esquerdo, 4 s cada (16 s a volta), braços a 35°–45° do
   corpo, um passo curto a cada batida do **metrônomo** (uma por segundo).
7. **O rosto** na marca B (0,65 m): 4 fotos na resolução cheia, uma a cada 2 s, com a voz pedindo cada expressão (neutro,
   sorriso, boca aberta em "A", sobrancelhas franzidas). Cada foto toca o **obturador triplo**.
8. **Os gestos**, um passo atrás da marca A: 3 s **parado** (respirando), 4 s **andando no lugar** e 3 s de **saudação**
   devagar (uns 70% da velocidade). Cada um vira um clipe do personagem.
9. **O ditado**: depois do acorde, diga o que a IA deve criar (ex.: "IA, gere textura de armadura desgastada em 256 por
   256 aplicada sobre o meu tronco"). Diga **"encerrar sessão"** no fim.
10. **O envio**: toque no botão 7.

Os comandos de voz em qualquer etapa: "iniciar captura", "repetir pose", "modo isolamento", "modo contexto",
"encerrar sessão".

## 6. No Studio (a aba 🧱 Modelos 3D → 📱 Captura da janela do PS2)

1. **📡 Prévia ao vivo** (opcional, durante a gravação): ligue no Studio e toque em PRÉVIA NO PC no app. O esqueleto
   aparece na tela do PC enquanto você grava. Com o campo do IP vazio, o app manda para toda a rede de casa.
2. **📥 Receber do celular**: digite o IP e o código que o app mostra no botão 7 (ou clique em **🔎 Achar o celular**,
   que procura o app na rede). O Studio confere cada arquivo pelo SHA-256 e guarda em `assets/captura/<data>`.
3. Escolha a sessão na lista e clique em **🧍 Gerar personagem**. O pipeline do PC (`tools/captura_pc`, no Python da AMD)
   leva uns 30 s no teste sintético e põe o resultado em `assets/personagem/personagem.glb`. Se já havia um `.glb` lá,
   ele vai para `assets/personagem_antigo/` (nada é apagado). O build leva o personagem para o jogo.
4. **🎙 Gerar os pedidos da voz**: cada pedido do ditado vai para a esteira dele (o objeto 3D pela Produção IA, a textura
   pela IA de imagem, o som pelos efeitos por IA, a música pela música por IA). O que falta instalar aparece no registro.

### 6.0 A pose no jogo, ao vivo (opcional)

Com o personagem já no projeto (o `personagem.glb` gerado no passo 3, um `.glb` com os ossos do Mixamo ou um personagem
pronto do Studio), clique em **🎮 Pose no jogo** (ele liga a prévia junto) e rode o **build de teste** do jogo (o que
mostra o FPS no canto) no Play!, no PCSX2 ou no console pelo ps2link. Toque em PRÉVIA NO PC no app: o personagem do jogo
faz o seu movimento, com a luz, a câmera e o chão do jogo. O Studio grava a pose em `pose_ao_vivo.bin` na pasta `build`
do projeto e na `vfs/host` do Play!; o jogo lê a cada 4 quadros (~15 poses por segundo chegam do celular; o jogo mistura
para não andar aos saltos). O atraso fica em uns 0,2 a 0,4 s. Desligar o botão apaga o arquivo e o jogo volta aos clipes
na hora; se o Studio fechar sem desligar, o jogo volta sozinho depois de 3 s sem pose nova. A ISO final (FPS=nao) não
tem nada disso. Os ossos que o personagem não tem seguem o pai (o personagem pronto não tem as mãos nem os pés).

### 6.1 O FreeMoCap (opcional, com 2 ou mais câmeras)

Com o FreeMoCap aberto no PC, os botões **🎥 Mandar para o FreeMoCap** (os vídeos da sessão vão para ele processar, sem
abrir o Blender) e **🎥 Trazer do FreeMoCap** (a gravação processada mais nova vira o clipe com o nome do campo ao lado,
"andar" por padrão) ligam os dois programas. Com **uma câmera só** o FreeMoCap não tem profundidade (o Studio avisa): o
ganho dele é com 2 ou mais câmeras (o celular e webcams) calibradas pelo tabuleiro ChArUco, e com um flash de luz no
começo da gravação para alinhar os vídeos (o vídeo do celular vai sem som). Se a janela dele ficar em "Connecting..."
sem câmeras, o servidor dele ainda atende: o Studio fala direto com ele.

### 6.2 O 📐 Modelo 3D exato e o roteamento sozinho (item 57)

- Ao receber, o Studio lê o tipo do pacote: as tomadas do **🎬 Filme 3D** vão sozinhas para a aba 🎬 Filme 3D (cada uma
  vira um filme); o **🧍 Modelo 3D** fica na lista "Sessões recebidas".
- **📐 Modelo 3D exato**: a fotogrametria da sessão escolhida (os dois jeitos), pelo COLMAP e pelo OpenMVS na CPU (instale
  uma vez com `sh tools/fotogrametria_setup/instalar.sh`). A malha exata, em metros e com a pele, fica em
  `assets/modelo_exato/<sessão>/`, com o `relatorio_exato.json` (as fotos que entraram, o erro das poses, a profundidade,
  o tempo de cada passo). A caixa **Centro da pessoa** escolhe como separar a pessoa da sala: Auto (o centro do app,
  trocado pelo da malha se ele errar mais de 30 cm), só o do app ou pela malha.
- **🧍 Exato → jogador** e **🧑 Exato → ator**: a versão reduzida para o PS2 (4.500 e 2.000 triângulos), com o esqueleto
  da engine encaixado. Para o PS1 (as peças rígidas):
  `ps1cli ps2 modelo-exato <sessão> <projeto do PS2> --sem-gerar --ps1 <projeto do PS1>`.

## 7. O que o pipeline do PC faz

O **📐 Modelo 3D exato** (item 57, `tools/captura_pc/fotogrametria.py`): o COLMAP acha de onde saiu cada foto e a nuvem de
pontos; o OpenMVS faz a malha densa e a pele; o código próprio põe a malha em metros e de pé pelas poses do ARCore (ou
pelo anel das câmeras e a altura), confere a escala pela profundidade e separa a pessoa da sala. Medido nesta máquina e
contra a verdade: ver [ANALISE_PEDIDO_57_APP_MODELO_E_FILME.md](ANALISE_PEDIDO_57_APP_MODELO_E_FILME.md).

O **🧍 Gerar personagem** (o jeito de antes, pela silhueta):

- a **malha base** de 1.800 a 2.500 triângulos (com anéis extras nas juntas), nos 25 ossos do personagem (2 por vértice);
- o **ajuste pelas silhuetas** da volta (cada ponto da malha anda até a borda da pessoa em cada vista, com a câmera de
  perspectiva achada pelos pontos);
- a **textura** das vistas (o rosto pela foto do close), com o ganho de cada vista igualado, a luz grossa tirada, a
  oclusão de ambiente assada no Blender e o fone e a grade de caneta apagados;
- a **grade do rosto** (as interseções e o quanto cada uma andou em cada expressão, no `personagem_grade.json`);
- os **clipes** (parado, andar, acenar) tirados dos 32 pontos que o celular gravou.

## 8. O teste no seu celular (o que só dá para provar com ele)

O app compila e a lógica dele tem testes; a câmera, o áudio e a rede só dá para provar no aparelho. O aparelho de
referência é o seu **Samsung Galaxy A52s 5G** (Android 11 ou mais novo, arm64: o APK serve). O roteiro:

1. Instale (seção 2) e abra. Confira que a tela mostra a câmera, as linhas do esqueleto e os números (distância, lente,
   inclinação, braços, luz, foco). **Mande uma foto da tela.**
2. Toque em MANUAL: o PDF tem de abrir. Toque em CHECKLIST: os 7 itens.
3. Com o fone Bluetooth ligado, o botão 3 tem de mostrar o fone. Diga "repetir pose": o status tem de mudar.
4. No A52s, toque em 1 CAM: tem de trocar entre a traseira (64 MP) e a frontal (32 MP); sem webcam USB, o app avisa e
   volta para a traseira.
5. Faça uma sessão inteira (seção 5). Anote: o gating aprovou em cada etapa? A voz e os sons saíram no fone? As 4 fotos do
   rosto foram tiradas? O ditado apareceu na tela?
6. No Studio, ligue a prévia e confira o esqueleto ao vivo; depois receba a sessão e gere o personagem.
7. **Mande para a conversa:** o tamanho das fotos do rosto (em `fotos/`, para saber se vieram nos 64 MP), o registro do Studio (a caixa de texto da aba Captura), o `personagem_relatorio.json` da
   sessão e, se algo falhar, o que a tela do app dizia. Os limites do gating são valores iniciais: se o seu aparelho
   reprovar sempre num critério (a nitidez, por exemplo), o número é ajustado com a medida dele.

### 8.1 O teste do 🎬 Filme 3D no seu Galaxy A52s 5G (item 54b)

O modo Filme 3D grava tomadas `.PSMOV3D` com o corpo, as 52 feições do rosto, os dedos (21 pontos por mão), a câmera
virtual (pelo ARCore) e o áudio, tudo no mesmo relógio. Só o aparelho prova a câmera do ARCore, as 3 IAs juntas e o
quanto de quadros por segundo a análise aguenta. O roteiro:

1. Antes: na Play Store, atualize o **"Google Play Services para AR"** (o A52s 5G está na lista do Google). Instale o APK
   novo (seção 2).
2. Abra o app, toque em **🎬 Filme 3D** na abertura e em **▶ COMEÇAR A GRAVAR**. Aceite a câmera e o microfone. Se o app pedir para instalar o ARCore, aceite e
   volte para o app. **Mande uma foto da tela:** a linha de cima tem de dizer `corpo ✓ · rosto ✓ · mãos 2 · câmera
   rastreando` com você (ou outra pessoa) na frente da câmera traseira, a 2 ou 3 m, de corpo inteiro, com as mãos à vista.
3. Ande devagar com o celular em volta do ator (meio passo para o lado): a câmera tem de continuar "rastreando". Se ficar
   "procurando", aponte para um chão ou uma parede com textura (o ARCore precisa de detalhes na imagem).
4. Escreva a altura do ator no campo, toque em **● GRAVAR TOMADA**, peça ao ator para falar uma frase, abrir e fechar a
   boca, piscar, olhar para os lados e abrir e fechar as mãos, e toque em **■ PARAR** depois de uns 20 s. Grave uma 2ª
   tomada. O status mostra quantos quadros cada uma teve.
5. Toque em **WI-FI: MANDAR AO PC** e, no Studio (aba 📱 Captura da janela do PS2), digite o IP e o código e receba. O
   registro tem de mostrar, para cada tomada, `tomada conferida (N quadros, X s no relógio do áudio a 48000 Hz, rosto
   em ..., mãos em ..., câmera pelo ARCore em ...)`.
6. **Mande para a conversa:** a foto da tela do passo 2, o registro do Studio do passo 5 e as duas tomadas
   (`assets/captura/<data>/tomadas/*.psmov3d`). Com elas eu meço: quantos quadros por segundo a análise deu (o celular
   filma a 30, mas as 3 IAs no processador podem dar menos), se o relógio do áudio bate com a duração falada, e se o
   olhar e as feições mexem quando o ator pisca e olha para os lados.

Sem o ARCore (outro celular), o modo grava com a câmera parada (o aviso aparece na tela). No Studio as tomadas vão
sozinhas para a aba 🎬 Filme 3D; lá, a linha do tempo tem a pista do **Flash** (⚡ Flash aqui: o único efeito do filme,
que sai no vídeo e no tempo real dos dois consoles; tremor, filtros e partículas são do jogo).

### 8.2 O teste do 🧍 Modelo 3D no seu Galaxy A52s 5G (item 57, DT-390 a DT-395)

1. Abra o app: a abertura tem de mostrar os dois botões grandes. Toque em **🧍 Modelo 3D**: a voz lê o passo a passo.
   Abra o CHECKLIST e o MANUAL do jeito 1 e do jeito 2 (cada um tem os seus). **Mande uma foto de cada tela.**
2. Toque em **▶ COMEÇAR (Jeito 1)**. A linha de cima tem de dizer "ARCore: fotos de L×A · com a profundidade" (ou "sem").
   **Anote o tamanho.** Com outra pessoa parada em pose A, toque em ▶ COMEÇAR e faça as 3 voltas seguindo a voz.
   Anote: a voz guiou (o lado, as fotos que faltam)? Quantas fotos no fim (a linha amarela)? Alguma foto tremida?
3. Toque em 🎥 VOLTA DO VÍDEO, dê uma volta e pare. Toque em ✔ TERMINAR E MANDAR e receba no Studio: o registro tem de
   dizer "🧍 Modelo 3D (jeito 1, em volta)".
4. No Studio, **📐 Modelo 3D exato** e depois **🧍 Exato → jogador**. **Mande para a conversa:** o
   `relatorio_exato.json` (o tempo e o erro das poses do ARCore), uma imagem da malha no Studio e o registro.
5. Faça também um pacote do 🎬 Filme 3D: no Studio, as tomadas têm de aparecer sozinhas na aba 🎬 Filme 3D.

## 9. O que ainda falta (ver [../DIVIDAS_TECNICAS.md](../DIVIDAS_TECNICAS.md), DT-131 a DT-139 e DT-144, o corpo Anny)

Desde 19/10: o `personagem.glb` sai com as expressões do close (sorriso, boca aberta, franzido) como alvos de morph, que o
jogo mistura com o `ps2.morph_pesos` (DT-136); para medir a taxa da prévia no celular, `adb logcat -s PS2Scan3D` mostra
"analise: N quadros/s" a cada 2 s (DT-137).

- o recorte do fone pela IA (o Grounding DINO + SAM 2, já baixados) só roda com a placa de vídeo; sem ela, valem as
  regiões das orelhas e do peito do manual. O corpo Anny, o LaMa e o Whisper small já estão ligados
  (`sh tools/ia_workers/instalar_captura.sh` instala tudo, com o SHA-256 conferido);
- o SAM 3D Body: a licença permite, mas os pesos pedem o seu pedido de acesso no Hugging Face;
- o teste no celular (seção 8).
