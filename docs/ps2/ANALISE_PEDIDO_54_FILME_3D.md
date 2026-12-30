# Item 54 — O "Estúdio de Filme 3D": captura de corpo, jeitos e rosto, e a aba de filme (2026-10-17)

Pedido do usuário em 2026-10-17 ("coloque na fila e veja o que é lógico e se bate as devidas informações"): 4 imagens com
as fórmulas (seção 1, A a E) e um texto em 6 módulos — a matemática e a física do movimento, a captura simultânea de
corpo, mãos e 52 feições do rosto no app Android, uma aba nova "🎬 Estúdio de Filme 3D & Mocap" no Studio, a
exportação em 3 modos, o `ps1cli filme3d` e 4 áreas de teste. Pela regra 1 do `CLAUDE.md`, isto é a análise; a fila
começa depois das frentes de que depende.

## 1. As fórmulas e os números conferem?

| Afirmação | Confere? | Observação |
|---|---|---|
| Brown-Conrady (k1, k2, k3 radiais; p1, p2 tangenciais) nas coordenadas normalizadas | ✅ A fórmula está certa | ⚠ Ela leva o ponto **sem** distorção para o ponto **com** distorção (o modelo direto). Para corrigir a foto é preciso o **inverso**, resolvido por iteração (5 a 10 passos de ponto fixo, ou Newton). Aplicar a fórmula como está, no pixel medido, distorce de novo em vez de corrigir |
| A volta ao 3D: X = (u − cx)·Z / fx, Y = (v − cy)·Z / fy, Z = Z(u, v) | ✅ Certa | ⚠ Um celular comum **não mede** Z em metros. Ou a profundidade vem estimada (o Depth-Anything dá a distância relativa, não em metros), ou a escala vem da altura informada do ator e do corpo-modelo (o Anny, item 32). O texto supõe um Z(u, v) que não existe sem sensor de profundidade |
| PS1: sem FPU, Q4.12 com 1,0 = 4096, `clamp(⌊x·4096 + 0,5⌋, −32768, 32767)` | ✅ Certo | É o que a engine já usa (`Ps1QuaternionQ12`, `CharPoseCodec`). O arredondamento por `⌊x + 0,5⌋` puxa os negativos meio passo para cima; para simetria, `round` com o sinal (como o C# faz com `MathF.Round`) |
| PS1: 1 m = 1024 unidades da GTE em int16 | ✅ Certo | É a escala do jogo (`ATMO_UNITS_PER_METER 1024`). O int16 vai a ±32 m: cenas maiores precisam de posição em int32 ou de troca de origem (já é assim nas salas) |
| PS1: scratchpad em 0x1F800000, 1 KB | ✅ Certo | Já existe `runtime/include/ps1_scratchpad.h`. A pilha de matrizes de 32 ossos (32 × 32 bytes = 1 KB) ocupa o scratchpad inteiro: dá para usar só uma parte, por grupo de ossos |
| PS2: 16 bytes para DMA/VIF1 e 64 bytes para a linha de cache do EE | ✅ Certo | É a regra da engine |
| PS2: o `XYZ2` do GS em ponto fixo 12.4 | ✅ Certo | X e Y em 16 bits com 4 de fração; o Z em 32 bits. O `vu1.vsm` já converte (FTOI4) |
| Filtro 1€: x̂ₙ = αₙxₙ + (1 − αₙ)x̂ₙ₋₁, α = 1/(1 + τ/Δt), τ = 1/(2π fc), fc = fmin + β·\|ẋ̂\| | ✅ Certo (Casiez, 2012) | **Já existe** (`Ps2/Captura`, item 36b) |
| SLERP com Ω = arccos(q0·q1) e α = (t_VBlank − t0)/(t1 − t0) | ✅ Certo | ⚠ Faltam 2 cuidados: se q0·q1 < 0, trocar q1 por −q1 (o caminho curto); e com Ω perto de 0, cair para a interpolação linear normalizada (senão divide por quase zero) |
| "60 Hz = 16,666 ms" e "30 Hz = 33,333 ms" | ⚠ Quase | O NTSC dos dois consoles é **59,94 Hz** (16,683 ms por quadro) e o PAL é 50 Hz. Usar 60 exatos faz o som e a imagem escorregarem ~3,6 s por hora de filme. A grade tem de ser a do modo de vídeo do projeto |
| O relógio mestre pelas amostras do áudio a 44.100 Hz | ⚠ A ideia está certa, o número não | A maioria dos celulares Android grava a **48.000 Hz**. O relógio deve usar a taxa real do arquivo (t = amostra / taxa). Depois o som vai para a taxa de cada console (PS2: 48.000; PS1: 44.100 na SPU, 37.800/18.900 no XA) |
| FK: M_global(i) = M_global(pai) · T(p) · R(q) | ✅ Certo | Já é assim no Ps2Personagem e no PS1 |
| IK de 2 ossos pela lei dos cossenos: θ_joelho = π − arccos(clamp((L1² + L2² − d²)/(2·L1·L2))) | ✅ Certo (θ é a dobra do joelho) | **Já existe** no PS2 (`ik.c`, IKTEST, IKRAMPA). No PS1 entra pela 52d, se couber no tempo do quadro |
| Verlet amortecido com mola até a âncora | ✅ Certo (massa 1) | Novo. Precisa de passo fixo (o do quadro) e de limite de distância, senão explode com quadros lentos |
| Centro de massa P = (1/M)·Σ mᵢpᵢ | ✅ Certo | ⚠ As massas de cada osso não vêm da captura: usar uma tabela antropométrica (fração da massa por segmento, valores publicados). Os valores têm de ser citados, não inventados |
| Morph + skin: v_morph = v_base + Σ wₖΔvₖ e v_final = Σ (2 ossos) bⱼ·Mⱼ·v_morph | ✅ Certo | Depende do morph da VU1 (DT-102, em andamento). Cada alvo custa memória da VU1 e do EE: limitar a poucos alvos ativos por quadro |
| PS1: a mandíbula, os olhos e a cabeça em Q12 + a troca de atlas de UV das expressões | ✅ Lógico | É o mesmo caminho do lip-sync do PS1 (52b) |
| "52 coeficientes de feições (FACS)" | ✅ Possível | O MediaPipe Face Landmarker (Apache-2.0) dá os 52 coeficientes no Android. Não são FACS puros (são os 52 do padrão do ARKit), mas servem para o mesmo fim |
| Os 32 ossos de "0 PELVIS" a "31 EAR_RIGHT"; os pés nas juntas 20, 21, 24, 25 | ✅ Bate | É o `Esqueleto32.kt` que já existe |
| "Articulação fina das mãos e dos dedos (juntas 7–10 e 14–17)" | ❌ Não bate | Essas juntas são só pulso, mão, ponta da mão e polegar (4 pontos por mão): não há dedos. Os dedos de verdade pedem o MediaPipe Hand Landmarker (21 pontos por mão, Apache-2.0), gravados à parte e ligados aos dedos do esqueleto de edição (item 53a), não aos 32 ossos |
| A trajetória da câmera pelo ARCore | ⚠ Possível com condições | O ARCore só roda nos celulares da lista do Google e pede o "Google Play Services para AR"; a biblioteca do app tem licença Apache-2.0. Sem ARCore, a câmera parada ou a trajetória pelo giroscópio (sem a posição) |
| Fotos de 64 MP | ⚠ Depende do celular | O app usa a maior resolução que o celular der |
| O áudio limpo e os fonemas ao vivo | ✅ Possível | A transcrição pelo Whisper (já autorizado para a captura) no PC; no celular, só o envelope |
| `TreatWarningsAsErrors = true` | ✅ Já é assim | `Directory.Build.props` |
| Os arquivos citados | ✅ Quase todos existem | `psxgte_matrix_ops.s`, `psxgte_isin.c`, `ps1_scratchpad.h`, `fmv.c`, `psxpress_mdec.c`, `StrFile.cs`, `CharPoseCodec.cs`, `orwf_anim.c`, `Esqueleto32.kt`, `Analise.kt`, `Blocos.kt`, `EditTimelineControl.cs`, `EditRenderer.cs`, `FogImage.cs`, `Props.cs`, `SamplerLibrary.cs`, `SoundSynth.cs`. **Não existem:** `Ffmpeg.cs` (o ffmpeg é chamado pelo `GameMusic`/`Ps2Imagens`) e `FeicoesFaciais.kt`, `Filme3dActivity.kt` (são novos) |

### O celular do usuário (informado em 2026-10-17): Samsung Galaxy A52s 5G

- **ARCore certificado** (está na lista do Google; precisa do "Google Play Services para AR" atualizado): a trajetória
  da câmera virtual do 54b pode ser gravada de verdade, com a posição e a rotação.
- **Câmera traseira de 64 MP** e **frontal de 32 MP**, vídeo até **4K a 30 quadros/s** nas duas.
- **O que isso muda no plano:**
  - **A taxa da captura de movimento é 30 quadros/s** (a do vídeo do aparelho), não 60. O Studio reamostra para a grade do
    console (59,94/50 Hz) pelo SLERP no tempo exato; os gestos mais rápidos que 1/30 s ficam suavizados, e o filtro 1€
    não inventa o que não foi filmado.
  - **Câmera virtual e rosto na mesma tomada:** o ARCore usa a câmera **traseira**, e o Android quase nunca abre as duas
    câmeras juntas. Então, no modo Filme 3D, quem filma segura o celular apontado para o ator: a mesma imagem da traseira
    dá a trajetória (ARCore), o corpo, as mãos e o rosto (MediaPipe). A frontal (32 MP) fica para o modo em que o ator
    filma a si mesmo, sem câmera virtual.
  - **As fotos de 64 MP** saem no modo de fotos das texturas, fora da gravação do ARCore (que entrega a imagem em
    resolução menor enquanto rastreia). O 4K a 30 fica para a referência de vídeo.

## 2. O que já existe e o que é novo

| Parte | Situação |
|---|---|
| A captura do corpo (32 pontos), o filtro 1€, o pé travado, o recebimento no Studio | **Já existe ou está em andamento** (itens 32 a 36 e 39, sessão da captura) |
| O lip-sync, o som abafado e o reverb | **Em andamento** (52b) |
| A mistura de animações, a câmera com amortecimento e tremor | **Em andamento** (52d) |
| O morph pela VU1 | **Em andamento** (DT-102) |
| O esqueleto de edição com dedos e o editor de aparência | **Na fila** (item 53) |
| As cinemáticas do PS2 (aba 🎬 Cinemáticas, `cinematica.c`) e as cenas do PS1 (`cutscenes.json`, `cutscene.c`, o editor de linha do tempo) e o editor de vídeo (`EditTimelineControl`, `EditRenderer`) | **Já existem** |
| O vídeo STR do PS1 (psxavenc, `fmv.c`) e o MPEG do PS2 (IPU, `mpeg.c`, a intro) | **Já existem** |
| **Novo:** as 52 feições do rosto e os dedos (Hand Landmarker) no app, o modo "Filme 3D" do app com várias tomadas, a câmera virtual (ARCore quando houver) e a prévia ao vivo; o pacote `.PSMOV3D`; o Verlet (cabelo, roupa, respiração); o centro de massa; o olhar e a mão presos a um ponto; a camada aditiva por cima da captura; os controles de "jeito"; o editor de curvas; o foley automático dos passos pelo piso; o "ducking" da música quando alguém fala; a exportação em 3 modos e o `ps1cli filme3d` | **Item 54** |

**Para não haver dois sistemas de cena:** a aba "🎬 Filme 3D" grava e lê os mesmos dados das cenas que já existem
(`cutscenes.json` no PS1, `cinematicas.json` no PS2) e reaproveita a linha do tempo e o editor de vídeo. O "modo 1"
(cena em tempo real) é exportar para eles; o "modo 2" (vídeo) é o STR e o MPEG que já existem; o "modo 3" (MP4) é o
ffmpeg que já é usado.

## 3. A ordem (depois das frentes de que depende)

1. **54a** — a matemática que falta, no Core e nas engines, com os cuidados acima (Brown-Conrady inverso, SLERP pelo
   caminho curto, a grade de 59,94/50 Hz, a taxa real do áudio, o Verlet com passo fixo, o centro de massa com a tabela
   citada) e o teste `TESTE_MATEMATICA_GEOMETRIA_ALINHADA`.
2. **54b** — o app: as 52 feições e os dedos no mesmo quadro, o modo Filme 3D, a câmera virtual e o `.PSMOV3D`
   (depois da sessão da captura).
3. **54c** — a aba "🎬 Filme 3D" no Studio (PS1 e PS2) sobre as cenas que já existem: os 4 painéis, as 5 pistas, o
   foley automático e o ducking (depois do 52b, do 52d e do 53).
4. **54d** — a exportação em 3 modos e o `ps1cli filme3d importar|renderizar`, com os testes
   `TESTE_SINCRONIA_PLL_1EURO_IK`, `TESTE_FEICOES_SIMULTANEAS_PS1_PS2` e `TESTE_FILME3D_AMBIENTACAO_EXPORT`.

## 4. O que foi feito (54a e 54b, 2026-10-18)

O código colado pelo usuário **não** foi usado: foi feita a versão certa, e cada teste também roda a versão errada e
confere que ela reprova (um teste que passa com a conta errada não prova nada).

| Correção | Onde ficou | O teste (e a versão errada que ele reprova) |
|---|---|---|
| O Brown-Conrady inverso por iteração | `Lente.Corrigir` (Newton com a derivada exata) em `src/Ps1Engine.Core/Filme3d/Filme3dMatematica.cs` | `BrownConradyInversoVoltaNoPontoDaBorda`: o canto da foto volta a menos de 1 milionésimo de pixel; a fórmula direta no pixel medido erra mais de 50 px |
| O Z pela altura do ator e pelo corpo Anny | `Escala.PelaAltura` (a altura informada ÷ a altura do Anny ajustado à captura, o `altura_anny_m` do pipeline), `Escala.PorReferencia`, `Escala.ProfundidadePelaAltura` | `VoltaAo3DUsaOZDaAlturaDoAtor`, `EscalaPeloCorpoDeReferencia` |
| A grade de 59,94/50 Hz pela taxa real do áudio | `GradeDeTempo` (frações exatas em inteiros) | `GradeDeTempoNaoEscorregaEmUmaHora`: 1 h a 48.000 Hz = 215.784 quadros NTSC; os 60 Hz fixos dão 216.000 (3,6 s de deriva) |
| A reamostragem de 30 para a grade | `GradeDeTempo.Reamostrar` (o tempo exato de cada quadro e o SLERP) | `ReamostraDe30ParaAGradeDoConsole` (com 3 quadros perdidos); o "quadro q = chave q/2" escorrega |
| O SLERP pelo caminho curto e o nlerp perto de zero | `Quaternios` (o mesmo limite 0,9995 do `esqueleto.q_slerp`) e, no PS1, `Ps1QuatQ12.Nlerp` e o `ToQ12` arredondado pelo sinal | `SlerpPeloCaminhoCurtoEPertoDeZero` (sem o caminho curto o meio fica a 175°; o SLERP puro dá NaN), `Ps1Q12ArredondaPeloSinalENlerpPeloCaminhoCurto` |
| O Verlet com passo fixo e limite | `CorrenteVerlet` (o acumulador e no máximo 4 passos por quadro), `Respiracao` só com peso | `VerletComPassoFixoNaoDependeDoFps` (60, 30 e um FPS de 42 a 61 dão o mesmo; sem passo fixo, outro resultado), `VerletComLimiteAguentaOQuadroLento` (o quadro de 0,5 s: o ingênuo explode) |
| O centro de massa com a tabela citada | `CentroDeMassa.Tabela`: Dempster (1955), publicada por Winter, *Biomechanics and Motor Control of Human Movement*, 4ª ed. (2009), Tabela 4.1 | `CentroDeMassaPelaTabelaCitada` (a média dos 32 pontos dá outro centro) |
| O olhar e a mão presos a um ponto | `Mira.Olhar` (limitado, como o `Ik_Olhar` do PS2) e `Mira.MaoNoPonto` (o `PeTravado.Ik2` da captura, com os ossos da pessoa) | `OlharPresoAoPontoComLimite`, `MaoPresaAoPontoChegaPelaFk` (girar num eixo só não alcança) |
| As mesmas contas no PS2 | `engines/ps2/modelo3d/src/filme_mat.c` (copiado para o MeuJogoPS2 e o Farol) e o autoteste `FILMEMAT` na área nova `TESTE_MATEMATICA_GEOMETRIA_ALINHADA` (as áreas antigas não mudaram de nome) | `FILMEMAT` no gate `ps2`; `Ps2Filme3dTests` confere que as tabelas do console são as do Studio |
| As 52 feições pelos nomes, o olhar de verdade, os dedos | O app (seção 9.7 do [ECOSSISTEMA_CAPTURA.md](ECOSSISTEMA_CAPTURA.md)) | `Filme3dTest` (o índice 25 pega outra feição; sem as íris o olhar fica sem medida, não 0) |
| O `.PSMOV3D` em little-endian, com versão, sem o WAV inteiro na memória, pelo `Recebimento` | `GravadorPsmov3d` (app) e `Psmov3d` (Studio, `src/Ps1Engine.Core/Ps2/Captura/Psmov3d.cs`) | `Filme3dTest.psmov3dLittleEndianComVersaoEOAudioAosPedacos`; `Ps2Filme3dTests.RecusaABigEndianEAVersaoErrada` (o `DataOutputStream` do código colado é recusado com o aviso) |

**O que ficou para depois:** o 54c e o 54d (dependem do 52b, do 52d e do 53 no master); o teste no celular (DT-227, o
roteiro no [CAPTURA_GUIA.md](CAPTURA_GUIA.md), seção 8.1); a distorção da lente no Filme 3D (DT-228: o ARCore não dá os
coeficientes); o PS1 no console (DT-229).

## 5. O que foi feito (54c, 54d e a DT-229, 2026-10-19)

| Parte | Onde | A prova |
|---|---|---|
| O filme no projeto: o `filme3d.json`, a tomada copiada para `filme3d/tomadas`, o corte, as pistas, a câmera, a âncora, o filtro 1€ sem atraso (para a frente e para trás), o foley e o ducking | `src/Ps1Engine.Core/Filme3d/Filme3dCena.cs`, `src/Ps1Engine.Core/Filme3d/Filme3dAssar.cs` | `Filme3dTests` (a grade de 29,97 e não 30; a câmera do celular no espaço da cena e o ator parado enquanto ela dá a volta; a conta sem a pose do celular reprova) |
| O corpo, os dedos (Hand Landmarker), a mandíbula (`jawOpen`, o giro do `Boca_Girar`) e as 52 feições nos alvos de morph pelo nome | `src/Ps1Engine.Core/Filme3d/Filme3dPersonagem.cs`, `src/Ps1Engine.Core/Ps2/Captura/Ps2PoseAoVivo.cs` (os dedos e o antebraço sem a mão) | `Ps2Filme3dExportTests` (a falange aponta para onde o landmarker mandou; o queixo como o `Boca_Girar`) |
| O PS1: as peças viram o esqueleto (meia volta em Z, sem espelho), o clipe `f3d_nome` no jogador, a cena com a câmera em até 32 pontos-chave, o som `F3D01` e o `PASSO` | `src/Ps1Engine.Core/Filme3d/Filme3dPs1.cs`, `CharacterBuilder`, `Cutscene.cs` (`CUT_CLIP_FILME`), `GameSounds` | `Filme3dTests`; `FILMEPS1` na rodada "filme 3D" do gate `emulator` |
| A DT-229: o Q12 e o Nlerp em inteiros no console | `projects/MeuJogoPS1/src/filme_q12.c` | `FILMEQ12` (a tabela do Studio; a versão sem o caminho curto reprova) |
| O PS2 em tempo real: o clipe no jogador, o `filme3d_ia.c` (a câmera, o rosto, a conferência), a voz no disco, a marca "filme" da cinemática, `ps2.filme`; a cinemática no tempo da TV (1001/60000 s por quadro) | `engines/ps2/modelo3d/src/filme3d.c`, `cinematica.c`, `src/Ps1Engine.Core/Filme3d/Filme3dExportar.cs` | `FILME3DTEST`, `FILMEJOGO` (a rodada "filme 3D (54d)" do gate `ps2`) |
| Os vídeos: o desenho (o personagem, a câmera do filme, o campo de visão do console ou da lente do celular), o STR do PS1 pelo `videos.json`, o MPEG-2 do PS2 no formato da intro e o MP4 | `src/Ps1Engine.Core/Filme3d/Filme3dRender.cs`, `src/Ps1Engine.Core/Filme3d/Filme3dEstudio.cs` | `ODesenhoDoVideoMostraOPersonagem`; o `ps1cli filme3d exportar --modo video|mp4` rodado nos dois consoles |
| A aba 🎬 Filme 3D (as duas janelas) e o `ps1cli filme3d` | `src/Ps1Engine.Studio/Views/Filme3dPanel.cs`, `src/Ps1Engine.Cli/ProgramFilme3d.cs` | `AAbaFilme3dImportaMostraEExporta` |

**O que ficou para depois:** DT-330 a DT-339 (os atores, o vídeo no meio do jogo do PS2, o mundo no vídeo, o ducking do PS1, o
ator andando pela sala, os eixos do ARCore no aparelho, o espelho dos prontos no PS2, o campo de visão medido, o olhar, o
cabelo e a roupa). A DT-227 (o teste no celular) e a DT-228 (a lente) continuam esperando o usuário.
