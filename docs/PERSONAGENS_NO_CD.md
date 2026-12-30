# Personagens lidos do CD

A malha e as animações dos personagens (jogador e inimigos) **não ficam mais dentro do executável**. O build grava um arquivo por personagem em `assets/chars/PERSnn.CHR`, que vai para o CD em `\ASSETS\CHARS`, e o jogo lê cada um quando precisa.

| Quem | Quando é lido | Fica na memória |
|---|---|---|
| Jogador (e quem não é inimigo) | ao ligar o jogo | sempre |
| Inimigos | ao entrar na sala onde eles estão (`Combat_EnterRoom`) | até entrar numa sala com outros inimigos |

O espaço na memória tem tamanho fixo, calculado pelo Studio: quem fica sempre + o **maior grupo de inimigos de uma sala**, ou o maior inimigo sozinho, se for maior. Cada arquivo ocupa setores inteiros de 2048 bytes. Voltar para a mesma sala não lê o CD de novo.

## O ganho (MeuJogoPS1)

| | Antes | Agora |
|---|---|---|
| Executável (`MAIN.EXE`) | 358 KB | **240 KB** |
| RAM dos personagens | ~125 KB (todos juntos) | **90 KB** (espaço de 88 KB + tabela) |

O ganho cresce com o número de tipos de inimigo: o espaço segue a maior sala, não a soma de todos.

Num jogo com um só tipo de inimigo não há ganho de RAM. A CasaFechada usa 52 KB de espaço para 49 KB de dados, porque cada arquivo ocupa setores inteiros. O executável fica menor do mesmo jeito.

## O arquivo `.CHR`

| Parte | Formato |
|---|---|
| Cabeçalho (16 bytes) | `PCHR`, versão 1, peças, clipes, tamanho do arquivo |
| Vértices de cada peça | `SVECTOR`, 8 bytes, alinhado em 4 |
| Triângulos de cada peça | `RenderTri`, 18 bytes, alinhado em 4 |
| Poses de cada clipe | `CharPose`, 16 bytes, quatérnio + posição ([POSES_COMPACTAS.md](POSES_COMPACTAS.md)) |

- **No executável:** o `characters_data.c` guarda só a tabela (nomes, perfil, quantidades), onde cada parte começa no arquivo e a soma dos bytes.
- **Na leitura:** o jogo confere o cabeçalho e a soma. Se o CD não trouxe o que o Studio gravou, aparece `CHARLOAD FAIL` e o personagem não é desenhado.
- **Na compilação:** o `character.c` confere os tamanhos dos tipos.

Um personagem ainda não lido não é desenhado e não anima: o código confere antes de usar.

## Limite

- Ler um inimigo do CD leva alguns quadros, e isso acontece ao trocar de sala.
- Se um autoteste ou script pedir um inimigo que não cabe junto com os da sala, o jogo solta os inimigos e lê o novo. Aparece o aviso `CHARLOAD aviso: soltou os inimigos`, e os que já estavam na sala somem até a próxima troca. No jogo normal isso não acontece, porque o espaço cabe o maior grupo de uma sala.

## Prova

- **CHARLOADTEST (emulador):**
  - o jogador está na memória;
  - para cada sala com inimigos, ficam na memória exatamente os inimigos dela e os outros são soltos;
  - o espaço não passa do limite;
  - voltar à mesma sala não lê o CD de novo.
- **Outros autotestes:** CHARTEST, ENEMYTEST, CHARDRAW e ENEMYDRAW continuam passando com os dados vindos do CD.
- **`CharactersOnCdTests`:** confere o formato byte a byte contra a ordem do `characters.h`, a soma, a tabela sem dados, o tamanho do espaço e os arquivos velhos apagados.
- **Gate `assets`:** confere cada `.CHR` (cabeçalho e tamanho).
