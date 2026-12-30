# Análise: o plugin do FreeMoCap e as IAs 3D (Hunyuan3D-2, TRELLIS + ComfyUI, "Marionetta") — 2026-10-17

Pedido do usuário em 2026-10-17: verificar 3 IAs de 3D (porque o SAM 3D Body da Meta pede CUDA) e criar um plugin que ligue
o celular ao FreeMoCap instalado no PC pela rede local (ou pelo Quick Share ou pelo Bluetooth), avisando se fotos e vídeos
chegarem corrompidos e sugerindo melhorias. Pela regra 1 do `CLAUDE.md`, isto é a análise; o código espera o aval.

## 1. As IAs de 3D

| IA | Licença | Roda na placa AMD (RX 9060 XT)? | Serve para quê aqui | Recomendação |
|---|---|---|---|---|
| **Hunyuan3D-2** (Tencent) | Tencent Hunyuan 3D 2.0 Community License: o território exclui só a União Europeia, o Reino Unido e a Coreia do Sul (o Brasil está dentro); comercial livre abaixo de 1 milhão de usuários ativos por mês; quem distribuir leva o arquivo "Notice" | A **forma** (o gerador de malha, PyTorch puro) deve rodar no PyTorch da AMD. A **textura** dele pede o `custom_rasterizer`, uma extensão em CUDA: não roda na AMD. A textura sai pelo caminho que já existe (a projeção do Stable Fast 3D ou a nossa) | Um 3º motor de modelagem da Produção IA (objetos e criaturas), com a forma melhor que o TripoSR e o Stable Fast 3D. Não substitui a captura do corpo | ✅ Vale testar: o download (o "2mini", menor, ou o "2" completo; vários GB) e a prova na AMD com aval |
| **TRELLIS** (Microsoft) + **ComfyUI** | O código e os pesos são MIT; o ComfyUI é GPL-3.0 (usado de fora, como o Blender) | **Não.** Precisa do `spconv`, do `flash-attn`, do `kaolin` e do `nvdiffrast`, feitos para placa NVIDIA. O `nvdiffrast` ainda tem licença **não comercial** (NVIDIA Source Code License). Pelo ComfyUI os nós do TRELLIS pedem as mesmas peças | — | ❌ Já estava recusado (passagem de contexto, seção 8: "TRELLIS (pede NVIDIA)"). Continua inviável nesta placa |
| **"Marionetta"** | — | — | — | ❓ Não achei nenhuma IA de 3D com esse nome (no GitHub só há um projeto 2D em Haskell e um gerador de pixel art). Preciso do link |

O SAM 3D Body: a licença permite, mas além do acesso pedido pela conta do usuário, a instalação oficial pede o Detectron2
compilado; se alguma parte for só CUDA, ele cai no mesmo caso do TRELLIS. Isso só se confere depois do download.

## 2. O plugin do FreeMoCap

**O que está no PC:** o FreeMoCap **2.0.0 alfa 25** (a versão para CPU), em `C:\Program Files\FreeMoCap`: uma janela Electron e
um servidor local (`freemocap_server.exe`, na porta 8005, sem a interface documentada). A pasta de dados é
`<FREEMOCAP_DATA>` (vazia: nenhuma gravação ainda).

**A licença:** o FreeMoCap é **AGPL-3.0**. O projeto recusa peças AGPL (como o YOLO da Ultralytics). Usar o FreeMoCap
como programa de fora, só trocando arquivos (os vídeos entram, o esqueleto 3D sai), é o mesmo caso do Blender (GPL): nada
do código dele entra no projeto nem no jogo. Mesmo assim, por ser AGPL, **a decisão é do usuário**.

**O que ele acrescenta de verdade:** o app do celular já roda o MediaPipe Pose (33 pontos) em cada quadro. O FreeMoCap
com **uma câmera** faz a mesma coisa (MediaPipe), então só com o celular ele não melhora nada. O ganho dele é com **2 ou
mais câmeras** (o celular e webcams, ou 2 celulares): a triangulação dá o 3D de verdade, sem o "chute" de profundidade de
uma câmera só. Para isso ele pede os vídeos sincronizados e a calibração com o tabuleiro ChArUco impresso.

**O plugin viável (a proposta):**

1. **O caminho do celular para o PC** chega sempre à mesma coisa: a pasta da sessão no PC, conferida pelo SHA-256 de cada
   arquivo (o `manifesto.json` do app já tem):
   - **Wi-Fi:** já existe (o app serve, o Studio baixa e confere);
   - **Quick Share:** o usuário manda a sessão (um `.zip` que o app passa a gerar, com o manifesto dentro) e o Studio vigia a
     pasta onde o Quick Share grava (a Downloads, por padrão), abre o `.zip` e confere cada arquivo;
   - **Bluetooth:** igual ao Quick Share (o Windows grava o arquivo recebido numa pasta). Aviso: o Bluetooth passa uns
     1 a 2 Mbit/s, então 100 MB de vídeo levam ~10 min. Serve para a sessão pequena (o esqueleto, as fotos), não para os
     vídeos.
2. **Do Studio para o FreeMoCap:** os vídeos da sessão (e os das webcams, se houver) viram uma pasta de importação no
   formato que ele lê (os `.mp4` sincronizados juntos), com a sincronia pelo relógio que o app já grava (`tempos.json`) e,
   para as webcams, por uma palma no começo (o pico do áudio).
3. **Do FreeMoCap para o personagem:** o esqueleto 3D que ele grava (os 33 pontos do MediaPipe por quadro) vira o
   `.SKEL32` (a mesma conta 33 → 32 do app) e entra no pipeline (o filtro 1€, o pé travado, os clipes).

**O que precisa de prova no PC do usuário antes do código:** o formato exato da pasta e dos arquivos de saída da versão
2.0 alfa (mudou entre as versões: `SynchedVideos`/`DataArrays` na antiga, `synchronized_videos`/`output_data` na nova) e
se o servidor dela processa uma pasta sem a janela. Isso se descobre com **uma gravação de teste** feita por ele na janela do
FreeMoCap (eu não mexo nas janelas dele).

**Dificuldade:** M. **Riscos:** a versão alfa mudar o formato; a sincronia entre o celular e as webcams; o AGPL.

## 3. Arquivos corrompidos: o que já existe e o que melhorar

Já existe: o SHA-256 de cada arquivo no manifesto e a conferência no Studio (o arquivo diferente não é gravado), o caminho
só dentro da sessão e o código de 6 dígitos. Melhorias propostas (com o aval):

1. **Continuar de onde parou** (o HTTP com `Range`): um vídeo grande que cai no meio não recomeça do zero;
2. **Tentar de novo sozinho** (3 vezes) um arquivo que veio diferente, antes de dizer que falhou;
3. **Abrir de verdade** cada foto e cada vídeo no PC (decodificar a imagem inteira, contar os quadros do vídeo) e comparar
   com o que o app gravou no manifesto (a largura, a altura, os quadros): pega o arquivo inteiro mas estragado na gravação
   do celular, que o SHA-256 não pega (ele confere a cópia, não a gravação);
4. **O `.zip` com o manifesto dentro** para o Quick Share e o Bluetooth, conferido do mesmo jeito;
5. **O relatório da recepção** na aba Captura: quantos arquivos vieram, quantos estragados, o que fazer.

## 4. O que foi feito com o aval (2026-10-17)

O usuário aprovou o plugin do FreeMoCap como programa de fora (sabendo que é AGPL), com o Wi-Fi, o Quick Share e o
Bluetooth, as 5 melhorias da recepção e o teste do Hunyuan3D-2 (o 2mini primeiro).

| Parte | Situação |
|---|---|
| As 5 melhorias da recepção | ✅ Feitas: o Studio continua o download pelo `Range` (o app responde 206), tenta de novo até 3 vezes, abre cada foto (SkiaSharp) e cada vídeo (o `ffprobe` conta os quadros) e compara com as medidas que o app passa a gravar no manifesto, e escreve o relatório da recepção (`Recepcao.cs`, `Ps2RecepcaoTests`) |
| O Quick Share e o Bluetooth | ✅ O botão "ZIP: QUICK SHARE / BT" do app manda a sessão num `.zip` pelo menu de compartilhar do Android; o Studio vigia a Downloads e a pasta do Bluetooth (👀 na aba Captura) e importa o `.zip` conferido (`VigiaRecepcao`, `Recebimento.ImportarZip`) |
| O Hunyuan3D-2mini | ◐ Instalado (`tools/ia_workers/instalar_hunyuan.sh`: o código preso no commit, os pesos "turbo" com o SHA-256 conferido) e testado (`tools/ia_workers/hunyuan_forma.py`): a forma do barco do Farol saiu certa, com as tábuas, na RX 9060 XT. Dois ajustes no trabalhador, sem mexer no código da Tencent: o DINOv2 do `transformers` 5 renomeou as peças (o checkpoint é traduzido na hora de carregar) e o `pymeshlab` (GPL) não é instalado. A 1ª rodada levou **38 min** (quase tudo a compilação dos núcleos da placa na 1ª vez) e deu 167.848 faces e peças soltas (agora tiradas). A 2ª rodada, para medir o tempo de verdade, foi parada para não atrapalhar o gate de outra sessão (DT-140) |
| O plugin do FreeMoCap | ✅ Feito (`tools/captura_pc/freemocap.py`, `FreeMoCapPonte`, os botões 🎥 da aba Captura). A janela do usuário ficou em "Connecting..." sem câmeras, mas o servidor dela atendia (numa porta escolhida na hora, a 53117, não a 8005 da documentação): a gravação de teste foi feita pela **API** dele, com um vídeo do corpo Anny girando. O formato real da 2.0 alfa 25: `freemocap_data/recordings/<nome>/` com `synchronized_videos/`, `annotated_videos/`, `tracker_schema.json` e `output_data/rtmpose_body_3d_xyz.npy` (quadros × 27 pontos do **RTMPose**, em **milímetros**, o Z para cima; os nomes no `.csv`), as mãos (21 pontos) e o rosto (68). Com **uma câmera** o eixo da profundidade sai **zerado** e a escala é a da imagem (o teste deu ~1 m de altura): a ponte avisa. A ida (`enviar`: sincronizar por um flash de luz com 2+ câmeras, importar, processar **sem o Blender**, que ele abriria sozinho) e a volta (`trazer`: o esqueleto vira os 32 pontos e um clipe da sessão) foram provadas no FreeMoCap de verdade; os testes usam um servidor falso (`test_captura_freemocap.py`, 6 testes) e o C# (`TrazerDoFreeMoCapViraUmClipeDaSessao`) |

### 4.1 Os dados que chegam estragados ou incompletos: o que a ponte faz e as melhorias

- **Os pontos perdidos** (o FreeMoCap não achou o corpo num quadro): a ponte conta (o aviso dá a porcentagem) e preenche pelo
  quadro vizinho de cada ponto;
- **a falta de profundidade** (uma câmera só): aviso; o clipe ainda serve (o giro dos braços e das pernas na frente da
  câmera), mas o que vai para a frente e para trás se perde;
- **o formato mudou** (outra versão do FreeMoCap): a ponte recusa e diz o que veio, em vez de ler errado.

Melhorias para a próxima rodada (com o aval): 1) o celular grava o som junto do vídeo (hoje o vídeo vai mudo, e a
sincronização com as webcams tem de ser pelo flash de luz, não pela palma); 2) usar a calibração do tabuleiro ChArUco do
FreeMoCap também para a câmera do celular; 3) trazer os dedos (as mãos do RTMPose, 21 pontos) para o esqueleto de edição
do item 53.

## Fontes

- FreeMoCap (AGPL-3.0): [GitHub](https://github.com/freemocap/freemocap), [documentação](https://docs.freemocap.org/documentation/getting-started-index.html)
- Hunyuan3D-2: [a licença](https://huggingface.co/tencent/Hunyuan3D-2/blob/main/LICENSE), [o Notice](https://huggingface.co/tencent/Hunyuan3D-2/blob/main/NOTICE), [o texto da licença](https://open.windriver.com/info/uni-license-list/licenses/tencent-hunyuan-3d-2.0-cla.html)
- TRELLIS e o nvdiffrast: [a issue no GitHub](https://github.com/microsoft/TRELLIS/issues/298)
- A busca por "Marionetta": [paolino/marionetta (2D, Haskell)](https://github.com/paolino/marionetta/blob/master/View.hs), [therebelrobot/marionette (pixel art)](https://github.com/therebelrobot/marionette)
