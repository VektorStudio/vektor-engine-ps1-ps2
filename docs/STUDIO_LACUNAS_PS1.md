# O que existe no código do PS1 e não tem tela no Studio (DS12, 20/11/2026)

O pedido do usuário (20/11): "O que mais ainda falta implementar? Verifique o código fonte e compare com o studio do ps1 e
ps2 o que falta dentro para por".

O levantamento foi feito por busca no código, só lendo. Foram lidos:
- os campos que o build e o runtime usam (`src/Ps1Engine.Core/World`, `Build`);
- os comandos do `ps1cli` do PS1;
- o catálogo de nós (`src/Ps1Engine.Core/Scripting/GrafoNos.cs`), comparado com os compiladores dos eventos e da IA e
  com o `engines/ps1/src/script_vm.c`.

Cada item foi procurado pelo nome no Studio do PS1 (`MainWindow*`, `Views/*` que não são do PS2). Três itens foram
conferidos à mão: o estilo da lanterna, o céu e o mar da sala.

Uma pista para ler a tabela: o `MainWindow.Mundo.cs` (`CamposDaSalaNoGrafo`) diz quais campos da sala o Studio edita. O
resto vem do `rooms.json` como está e é só guardado de volta.

Ficaram de fora:
- o que é interno;
- os autotestes e as provas do gate;
- as ferramentas de diagnóstico.

## O que falta (o PS1)

| Item | Onde | O que faz | Falta |
|---|---|---|---|
| O estilo da lanterna (`flashlightStyle`) | `Core/World/GameFlow.cs` | A clássica, ou presa ao tronco com o brilho na lente | **Feito (FR3, 20/11)**: a caixa "estilo" na Lanterna do jogador (`FlashlightViewModel.Style`); teste `OEstiloDaLanternaVaiParaORoteiro` |
| O céu da sala (`ceu`) | `Core/World/WorldFile.cs`, `WorldSky.cs` | Degradê, estrelas, brilho, semente | **Feito em 20/11 (DS12 a)**: 🗺 Mundo → 🌄 Céu, mar e luz |
| O mar da sala (`mar`) | `WorldFile.cs`, `WorldSea.cs` | Área, nível, paleta, espuma, correnteza (o Farol do PS1 usa) | **Feito em 20/11 (DS12 a)** |
| O terreno da sala (`terreno`) | `WorldFile.cs`, `WorldTerrainDef.cs` | A altura dos pés na sala aberta (regra 19) | **Feito (DS12 a e GP11, 20/11)**: a grade, o desnível, a inclinação e a regra 19 aparecem; o 🎲 Gerar o terreno desta sala faz o terreno e a malha do chão juntos (os morros, o barranco, a estrada, as portas no nível zero) |
| Os limites da subdivisão (`luzExtraMax`, `arestaTextura`) | `WorldFile.cs` | O teto da subdivisão pela luz assada; dividir as arestas longas | **Feito em 20/11 (DS12 a)** |
| A luz assada, a oclusão, a suavização e os quads (`luzAssada`, `oclusao`, `suavizacao`, `quads`) | `WorldFile.cs`; `ps1cli luz` | Ligar e ajustar a luz feita no PC | **Feito em 20/11 (DS12 a)**: a luz assada inteira, a oclusão, a suavização e os quads |
| A lâmpada que o script apaga (`ligavel`) | `World/PointLight.cs` | Fica fora da luz assada para o `apagar_luz` funcionar | **Feito em 20/11 (DS12 a)**: a caixa nas luzes pontuais da Cena (e o defeito de antes: mudar a posição, o alcance ou a cor voltava a lâmpada a fixa) |
| O sprite na sala (`altura`, `quadro`, `fps`, `frente`) | `WorldFile.cs` | Tamanho, quadro, animação, 8 direções | **Feito (FR3, 20/11)**: na aba 🎭 Sprites, os campos de altura, quadro, fps e frente ao pôr na sala, e o ✏ Gravar os campos no escolhido (`SpritesViewModel.MudarNaSala`); teste `SpritesAbaTests` |
| A tradução do jogo (`ps1cli idioma`, `traducao_en.json`) | `Cli/ProgramIdioma.cs`, `World/Idiomas.cs` | O inglês no jogo, pela IA local | **Feito (FR3, 20/11)**: botão na sub-aba 🧰 Ferramentas do jogo do ▶ Testar e lançar (`Ps1FerramentasCli`, `Views/Ps1FerramentasPanel.cs`); testes `Ps1FerramentasCliTests` |
| O alinhador (`ps1cli alinhar`) | `World/Alinhador.cs` | Acha e corrige o que flutua ou está enterrado | **Feito (FR3, 20/11)**: botão na sub-aba 🧰 Ferramentas do jogo do ▶ Testar e lançar (`Ps1FerramentasCli`, `Views/Ps1FerramentasPanel.cs`); testes `Ps1FerramentasCliTests` |
| A paleta da sala e as texturas padrão (`ps1cli texturas paleta-sala`, `gerar-padrao`) | `Cli/Program.cs` | A paleta comum da sala; o pacote padrão | **Feito (FR3, 20/11)**: botão na sub-aba 🧰 Ferramentas do jogo do ▶ Testar e lançar (`Ps1FerramentasCli`, `Views/Ps1FerramentasPanel.cs`); testes `Ps1FerramentasCliTests` |
| As regras clássicas (`ps1cli regras`, `limites`, `reduzir`) | `Cli/ProgramRegras.cs` | Confere os assets e o jogo contra as regras | **Feito (FR3, 20/11)**: botão na sub-aba 🧰 Ferramentas do jogo do ▶ Testar e lançar (`Ps1FerramentasCli`, `Views/Ps1FerramentasPanel.cs`); testes `Ps1FerramentasCliTests` |
| Provar que o jogo termina e o simulador (`ps1cli prova`, `simular`) | `Cli/ProgramNos.cs` | Mostra que dá para terminar o jogo | **Feito (FR3, 20/11)**: botão na sub-aba 🧰 Ferramentas do jogo do ▶ Testar e lançar (`Ps1FerramentasCli`, `Views/Ps1FerramentasPanel.cs`); testes `Ps1FerramentasCliTests` |
| Atualizar as animações dos personagens (`ps1cli animacoes`) | `Cli/ProgramIa.cs` | Os personagens ganham os clipes novos | **Feito (FR3, 20/11)**: botão na sub-aba 🧰 Ferramentas do jogo do ▶ Testar e lançar (`Ps1FerramentasCli`, `Views/Ps1FerramentasPanel.cs`); testes `Ps1FerramentasCliTests` |
| Comandos de eventos sem bloco: `final`, `terminar`, `matar_inimigos`, `ferir`, `curar`, `virar_sprite`, `relampago`, `raio`, `clima`, `rastro`, `distorcer`, `queimar_inimigos`, `pele` | `Scripting/ScriptCompiler.cs`, `engines/ps1/src/script_vm.c` | O runtime aceita todos | **Feito (FR3, 20/11)**: os 13 viraram blocos no catálogo do PS1 (`CatalogoNos`), com os opcionais (a força, a intensidade, os segundos); teste `OsBlocosNovosDoFr3CompilamEVoltamDoTexto` |
| As áreas de evento (`area`, `entrar_area`, `ficar_area`, `sair_area`) | `ScriptCompiler.cs` | Eventos por área do chão | **Feito (FR3, 20/11)**: o bloco "Área do chão" (com o "cada" e o "uma vez", escrito no começo do arquivo) e os três eventos de área; a leitura do texto volta para os blocos |
| `quando interagir SALA N` e `dar_item N quantidade` | `ScriptCompiler.cs` | A interação de uma sala só; dar vários de uma vez | **Feito (FR3, 20/11)**: os blocos "Quando interage numa sala" e "Dar vários do item" (os antigos continuam iguais, para os grafos gravados) |
| Ações da IA sem bloco: `agarrar`, `arremessar`, `alertar`, `atirar`, `perseguir_entre_salas`, `ir_para_cobertura` | `Scripting/AiCompiler.cs` | O golpe que agarra, o alerta, o tiro, a cobertura | **Feito (FR3, 20/11)**: as 6 viraram blocos da IA (a cobertura com o andando/correndo) |
| Organizar a biblioteca de samplers (`ps1cli samplers organizar`) | `Cli/Program.cs` | Arruma a pasta de amostras | **Feito (DS12, 28/11)**: os botões "Ver como a biblioteca de samplers ficaria" e "Organizar a biblioteca de samplers" na sub-aba 🧰 Ferramentas do jogo |

## O que não foi conferido

- O Studio não foi aberto: um campo pode ter tela com outro nome.
- Os arquivos `controls.json`, `cutscenes.json`, `fonts.json`, `music.json`, `sounds.json`, `videos.json` e `characters/`
  não foram lidos campo a campo; só se viu que cada um tem painel.
- As ações da IA não foram comparadas com o `ai_vm.c` (os eventos foram comparados com o `script_vm.c`).

## A ordem proposta

1. **Os campos da sala que faltam:** o céu, o mar, o terreno, a lâmpada `ligavel`, os limites da subdivisão, a luz
   assada completa e o sprite completo, no painel da sala. São todos campos que o build já lê.
2. **O estilo da lanterna**, nas Regras do jogo.
3. **Os blocos de nós** dos 13 comandos de eventos, das áreas, da sala e da quantidade, e das 6 ações da IA.
4. **As ferramentas do `ps1cli` com botão:** a tradução do jogo pela IA, o alinhador, a paleta da sala, as regras
   clássicas, a prova de que o jogo termina e a atualização das animações.
