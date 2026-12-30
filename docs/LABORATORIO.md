# O Laboratório do PS1

**Desde:** 2026-10-16 (decisão D4 do [ANALISE_FUNCIONALIDADES.md](ANALISE_FUNCIONALIDADES.md)).

As calculadoras de estudo que ficavam nas abas F7 a F10 da janela principal do Studio do PS1 agora ficam numa janela
própria, o **🧪 Laboratório**. Para abrir, use F7, F8, F9 ou F10, os botões 🧪 da barra ou o menu. Cada tecla abre a
janela num bloco diferente.

Nada do Laboratório vai para o jogo. As contas rodam no PC (o Core em C#). Mesmo assim, **cada número que a tela mostra
tem um teste que o confere contra uma fonte independente**: a mesma conta refeita de outro jeito (em ponto flutuante ou
por força bruta), o psx-spx (a documentação aberta do hardware) ou a nota técnica da Sony citada. A aba **📜 Provas** do
Laboratório mostra a mesma lista. Ela vem de `src/Ps1Engine.Studio/Views/LaboratorioProvas.cs`, e o teste
`LaboratorioTests.CadaProvaCitaUmTesteQueExiste` confere que cada teste citado existe.

Os testes abrem a janela, preenchem as caixas, chamam a conta como o botão chama e leem o texto da tela
(`tests/Ps1Engine.Tests/LaboratorioTests.cs`). Rodam no gate `python tools/verify/verify.py dotnet`.

## As provas

| Painel | O que mostra | Fonte | Testes |
|---|---|---|---|
| 🔴 Esfera vs Esfera | colisão, distância, penetração, normal, pontos de contato | geometria em ponto flutuante | `EsferaContraEsferaNaTelaBateComAGeometria`, `SphereContactMatchesDoubleGeometryOnRandomPairs` |
| 📦 AABB vs AABB | colisão, eixo mínimo, penetração, normal, quanto mover A | força bruta (empurrar de 1 em 1) | `AabbNaTelaBateComAForcaBruta`, `BoxContactMatchesBruteForcePushOut` |
| 📦🔴 Caixa vs Esfera | ponto mais próximo, distância, penetração, normal | geometria em ponto flutuante | `CaixaContraEsferaNaTelaBateComAGeometria` |
| ⚡ CCD Swept Sphere | tempo t, ponto do impacto, caixa de Minkowski | solução analítica | `CcdNaTelaBateComASolucaoAnalitica`, `SweptSphereHitTimeMatchesAnalyticSolution` |
| 🔄 Quatérnios Q12 & GTE 3x3 | W, X, Y, Z, \|q\|, vetor girado, matriz | rotação de Rodrigues em ponto flutuante | `QuaternioNaTelaBateComRodrigues`, `QuaternionMatrixMatchesRodriguesRotation` |
| 📟 Registradores | endereços, bits das interrupções, canais de DMA, DPCR no reset | psx-spx (I/O Map, Interrupts, DMA Channels, Memory Map) | `RegistradoresBatemComOPsxSpx` |
| 🌫️ GTE Fog | DQA, DQB, fator IR0, cor misturada | psx-spx (GTE: IR0 = DQB + DQA × H/SZ), o modelo 1/z | `NeblinaNaTelaBateComOModelo1SobreZ`, `GteDepthCueMatchesTheInverseZModel` |
| 🎵 Banco VAB & SPU RAM | endereço base, área de reverb, RAM livre | psx-spx (mapa da Sound RAM), tabela de reverb da Sony | `SoundRamNaTelaBateComOMapaDoPsxSpx`, `SizesMatchTheOfficialSonyTable` |
| 💾 Memory Card Save | 'SC', tipo, blocos, checksum | psx-spx (cartão), o XOR refeito no teste | `CartaoNaTelaBateComOFormato` |
| 💿 CD-XA & CdlFILTER | intercalação, canais, submode, codinginfo, volume | psx-spx (CD-ROM) | `XaNaTelaBateComOPsxSpx`, `XaInterleaveFollowsFromSectorCapacity` |
| 🎬 Cinema STR & MDEC | quadros, setores, cabeçalho de um quadro | o formato STR (Filefrmt) e o arquivo real do projeto | `StrPanelReadsTheRealStrOfTheProject`, `StrSectorHeaderFollowsTheSonyFileFormatsManual` |
| ⚡ I-Cache & Scratchpad | linha, etiqueta, conflito | psx-spx (i-Cache) | `ICacheNaTelaSegueOPsxSpx` |
| 🕹️ DualShock & NeGcon | valores dos motores, calibração do NeGcon | psx-spx (motores), nota técnica NeGcon (nota 30) | `ControlesNaTelaSeguemAsFontes` |
| 💿 CD Speed Switch Guard | espera depois da troca de velocidade, taxas do leitor | nota técnica CDSWITCH, psx-spx | `LeitorDeCdSegueACdswitch` |
| 📺 PAL vs NTSC & Delta | resolução, linhas, fator de tempo, área segura | guia PAL da Sony | `PalNtscSegueOGuiaPal`, `PalDeltaScaleIsTheRatioOfRefreshRates` |
| 🎵 SPU RAM & Reverb | área de reverb, endereço inicial, economia dos blocos de limpeza | tabela de reverb da Sony, nota técnica SPURAM | `ReverbESpuRamSeguemAsTabelas` |

As notas técnicas da Sony (NeGcon, CDSWITCH, palguide e SPURAM, do SDK 4.4 na pasta do usuário) serviram só para
conferir os números. O texto delas não foi copiado: o Studio e este documento citam a nota e escrevem a regra com
palavras próprias.

## O que a auditoria tirou ou corrigiu

Os testes acharam erros, e o confronto com as fontes achou afirmações sem base:

- **A normal da caixa contra a esfera** errava cerca de 2% em distâncias pequenas: o Core dividia pela distância
  arredondada para inteiro (17,3 virava 17). A conta da normal agora tira a raiz com 12 bits a mais. A esfera contra a
  esfera usava a mesma conta e foi corrigida junto.
- **O cache de instruções** só acusava conflito com os 12 bits de baixo iguais. Pelo psx-spx, o conflito acontece quando
  a linha (bits 11..4) é a mesma e a etiqueta (bits 31..12) é diferente. O exemplo do psx-spx, 80001234h e 800F1234h, não
  era acusado nem com 800F1238h.
- **O codinginfo do XA** só marcava mono ou estéreo. O bit 2 (18900 Hz) não aparecia.
- **A distância centro-ponto da caixa** mostrava o raio quando não havia colisão.
- **O "watchdog de 140 ms" do DualShock** não tem fonte. O psx-spx descreve outra coisa: um watchdog só no modo de
  configuração, de cerca de 1 segundo, que reinicia o controle. Saíram a constante, o texto e o botão de "simular".
- **A área segura de 85%** não tem fonte. O guia PAL pede de 8 a 16 pixels de margem, e a engine agora usa 16.
- **O "impulso J (e = 0,5)" e o "Baumgarte 80%"** saíram: eram uma conta inventada a partir da penetração.
- **O painel de registradores** mostrava estados ("HABILITADO", "ATIVO", "Todos os 11 IRQs", "SILÍCIO 100% CONFORME")
  escritos à mão, como se tivessem sido lidos. Agora mostra só os endereços e os bits do psx-spx, mais o DPCR no reset.
- **O árbitro de DMA** citava um "bug oficial" que nenhuma nota técnica achada descreve. Foi marcado como modelo sem
  fonte e, em 2026-10-17 (DT-116, decisão do usuário), saiu do Laboratório: o código (`Ps1DmaBusArbiter`) foi para
  `_arquivado/codigo_morto/silicon/`. O caso real que o jogo trata continua no `fmv.c` (o DMA do CD e o da saída do MDEC
  não andam juntos).
- **A "recomendação SCEE" de 15 fps e 24 bits** não tem fonte. No lugar, o painel do STR mostra quantos setores por
  quadro o vídeo do projeto usa (150 setores/s em velocidade dupla), que bate com a tabela do guia PAL.
- **O ganho de "10% a 15%"** de pôr a pilha no scratchpad não tem fonte. O texto agora diz para medir no jogo
  (PERFTEST).
