# A integração do pacote ps2e (item 37 do Anexo C)

O pacote `Documents/PS2-Engine-Handover` (o `PROMPT_INTEGRACAO_SDK_PS1_PS2.md` e o `HANDOVER_MASTER_BLUEPRINT.md`) foi
conferido contra o que a engine de PS2 já tem. A regra do próprio pedido: o que já existe fica como está; o que tem risco
de colisão ou de instalação não entra; nada das categorias VERMELHO ou EXCLUÍDO vai para o produto.

| Item do ps2e | O que já existe na engine | Decisão |
|---|---|---|
| 1. Personagem a partir de DFF + ANM (o `rw2ps2e.cpp` ou o porte para C#) | O personagem por GLB e os personagens prontos do Studio (`Ps2Personagem.cs`); o `RwDff.cs` lê as malhas sem esqueleto; a `orwf` (com o `orwf_anim.c`) já está no jogo | **Feito (2026-10-17, DT-109):** o porte para C# (`Ps2PersonagemRw.cs`): o `.dff` com skin e os `.anm` em `assets/personagem/` viram o jogador. Conferido contra arquivos gravados e animados pelo librw (MIT) e contra os 9 personagens dos exemplos do SDK das pastas do usuário (só leitura). Ver [RENDERWARE_PS2.md](RENDERWARE_PS2.md) |
| 2. Avaliação de pose no EE (`anim_sample`, `pose_to_world`, `skin_palette`, `mat44_vu0.S`) | `personagem.c` (`Personagem_Animar`/`Personagem_Pose`) e a paleta que alimenta o `VU1Motor_Skin`; `ik.c`; `simd.c` (a VU0 em macro) | **Ignorado (já existe)** |
| 3. Pacote de conteúdo `PK2E` | O `PACOTE.BIN` v2 (`pacote.c`, `disco.c`, `Ps2Projeto.GerarPacote`, LZ4) | **Ignorado (já existe)** |
| 4. `ps2e_skin.vsm` (4 ossos por vértice) | O skin de 2 ossos na VU1 (`VU1Motor_Skin` no `vu1.vsm`) | **Ignorado (risco):** as constantes `PS2E_VU1_*` usam endereços da memória da VU1 que a engine já ocupa (0 a 1023); só valeria como lote próprio e nenhum personagem do projeto precisa de mais de 2 ossos por vértice hoje |
| 5. Interface "Importar personagem RenderWare" e `ps1cli ps2 importar-rw` | A importação de `.dff` como objeto (`Ps2Importar.cs`) | **Feito (2026-10-19):** o `.dff` com skin agora é reconhecido como modelo com esqueleto (`Ps2Importar.TemEsqueleto`): na aba 🧱 Modelos 3D a tela pergunta se é o jogador, um ator ou um objeto parado, como no `.glb`. O jogador vai para `assets/personagem/` (o `.dff`, os `.anm` da pasta, os `.txd` e o `<textura>.png`; o `.glb` anterior sai, porque ganharia do `.dff`); o ator vai para `assets/atores/<nome>/` e o `atores.json` aponta o `.dff` (o build já lê o `.dff` pelo `Ps2Personagem.LerAtor`). Pela linha de comando: `ps1cli ps2 importar-rw <personagem.dff> [projeto] [--ator NOME]`. Prova: `Ps2ImportarRwTests` (o personagem gravado pelo librw vira o jogador com os 3 clipes e um ator que o build gera; o `.dff` sem skin continua objeto) |
| 6. Os testes do ps2e (`PS2E:FIM OK`, o `selftest` do C#) | — | **Não se aplica:** o código do ps2e não entrou; cada parte nova da engine tem o autoteste dela no gate `ps2` |
| Licença: bloquear `DESENHO=ps2gl` no disco | O `Makefile` já recusava `DEPURAR=1` no disco | **Integrado (2026-10-15):** o `Makefile` recusa `DESENHO=ps2gl PS2_ASSETS_DISCO=1` e o `Ps2Projeto.Compilar(disco: true)` também, com o motivo (LGPL-2.1) |
| Licença: o comentário "na forma do FluidSynth" no `musica.c` | — | **Integrado:** o comentário agora diz que os moduladores vêm da especificação SoundFont 2.04 (8.4) e que nenhum código do FluidSynth (LGPL) entra |
| Licença: os avisos de terceiros nos créditos e no disco | Os créditos (`creditos.c`, `ps2.creditos`) | **Integrado:** o `AVISOS.TXT` na raiz da ISO (`Ps2Avisos`, a lista do que o ELF linka de verdade) e as mesmas linhas no jogo pelo `ps2.creditos_avisos()` |

## O item 1 (histórico: o que faltava antes de 2026-10-17)

Um personagem RenderWare de verdade: o `.dff` com o skin (o plugin de pesos e as matrizes de bind) e pelo menos um
`.anm` dele. Com esses arquivos, o caminho é portar a leitura do skin e do ANM para o C# (junto do `RwDff.cs`, sem
copiar código proprietário), converter para o formato do `Ps2Personagem` (no máximo 2 ossos por vértice, os mais
pesados) e conferir a pose do 1º quadro contra o que a `orwf` lê do mesmo arquivo.
