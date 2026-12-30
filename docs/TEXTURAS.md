# Texturas (etapa C)

## O que dá para fazer

- **Pôr textura em paredes, piso, objetos e modelos 3D:**
  - no Viewport, selecione os objetos (cenário ou entidade) e escolha a textura no painel **Textura (selecionados)**;
  - **repetir a cada (m)** diz o tamanho de uma repetição da textura;
  - **(nenhuma)** volta para a cor por face;
  - tudo com desfazer (Ctrl+Z).
- **Biblioteca do projeto:** `assets/textures/tex_<nome>.tim`. Num projeto sem texturas, o Studio cria **8 texturas de exemplo**, simples, de 64×64 e 16 cores. Se você apagar uma, ela não volta sozinha.

  | Nome | Textura |
  |---|---|
  | `tijo` | tijolo |
  | `made` | madeira |
  | `pedr` | pedra |
  | `ladr` | ladrilho |
  | `conc` | concreto |
  | `meta` | metal |
  | `gram` | grama |
  | `terr` | terra |

- **Importar imagem** (PNG, BMP, JPG):
  - vira uma TIM de 16 cores, ou 256 com "256 cores";
  - é reduzida para caber em 256×256, com largura múltipla de 4;
  - o nome é curto, tirado do arquivo, porque vira o nome do CD;
  - a textura nova já vai para os objetos selecionados.
- **No Viewport:**
  - edição: textura com perspectiva certa, repetindo;
  - **Prévia PS1**: os mesmos pedaços do jogo, com a textura interpolada em linha reta na tela (afim). A deformação típica do console aparece igual.
- **No jogo:** cada sala carrega na VRAM só as texturas que usa, ao entrar.

## Como funciona

1. **UV automática (projeção em caixa).** Cada face usa o plano mais perto da sua normal: parede ao longo de X usa X e Y; parede ao longo de Z usa Z e Y; chão usa X e Z. A repetição é medida em metros: no mundo para o cenário, e na escala do objeto para as entidades.
2. **Corte por repetição.** O PS1 não repete a textura dentro de um triângulo, porque a UV de cada vértice é um byte dentro da página de textura. Então cada face é cortada nas linhas de cada repetição, e cada pedaço usa a textura uma vez, com UV de 0 a largura−1.
   - As faces retangulares (2 triângulos, como a face de uma caixa) são juntadas antes do corte, então **cada repetição vira 2 triângulos**.
   - Os pedaços pequenos também limitam a deformação afim.
   - Malhas com textura não passam pela divisão de 4 m, porque o corte já limita o tamanho.
3. **TMD com textura:** triângulo plano com textura, modo `0x24`. O layout segue o Filefrmt da Sony ("Flat, Texture": `U0 V0 CBA | U1 V1 TSB | U2 V2 0 | NORM0 VERT0 | VERT1 VERT2`), em `src/Ps1Engine.Core/Assets/Compilers/TmdWriter.cs`.
4. **Lugar na VRAM** (`src/Ps1Engine.Core/Textures/TexturePlan.cs`): o mesmo alocador do estágio do CD, calculado antes. O TMD já sai com a página (TSB, como o `getTPage` do SDK), a paleta (CBA, como o `getClut`) e a UV dentro da página.
5. **No PS1** (`projects/MeuJogoPS1/src/room_render.c`):
   - ao entrar na sala, as TIM da lista da sala (`texture_count`, `textures` em `world_rooms.h`) vão para a VRAM;
   - o desenho usa `POLY_FT3` com a cor = luz do jogo (128 = cor da textura) e neblina;
   - os triângulos colados na câmera continuam sendo divididos na hora, e a UV vai junto (pontos médios).

## Custo no PS1 (medido)

| | Sem texturas | Com texturas |
|---|---|---|
| Sala 1, cenário | 474 triângulos | **596** |
| Na tela, pela câmera do jogo | 167 | **183** (177 com textura) |
| Custo da sala | 114 linhas | **186 linhas** |
| Custo por triângulo | ~0,68 linha | **~1 linha** |

A cena inteira ficou em **360 linhas** (era 277). O jogo já rodava a 30 quadros/s nessa cena com os inimigos e continua a 30.

A **regra de peso do PS1** usa os dois custos. Para a sala 1, ela prevê 183 triângulos na tela, 177 com textura (iguais aos do jogo), e 349 linhas (o jogo mediu 360).

**Dicas para pesar menos:**
- repetições maiores (2 m com textura de 64 px é o comum);
- textura só no que a câmera vê de perto;
- 16 cores no lugar de 256 (metade da VRAM).

## Provas

- `tests/Ps1Engine.Tests/TexturesTests.cs`:
  - exemplos criados uma vez e lidos de volta;
  - o corte de uma parede de 4×2 m com repetição de 2 m dá 4 triângulos, com a UV dentro da textura e a área preservada;
  - as faces do cubo são juntadas (6 faces; repetição de 1 m dá 48 triângulos);
  - os bytes do triângulo com textura conferem com o Filefrmt;
  - página, paleta e UV são iguais às do estágio do CD e às macros do SDK;
  - a textura é guardada na cena, com desfazer;
  - a exportação da sala de exemplo traz triângulos com textura e a lista de texturas da sala;
  - textura inexistente faz o build acusar.
- `tests/Ps1Engine.Tests/TexturesUiTests.cs`:
  - o painel mostra a textura do objeto; trocar pelo combo e desfazer funciona;
  - repetição inválida é recusada;
  - o piso com textura tem várias cores no desenho, e sem textura volta à cor lisa;
  - importar um PNG de 100×50 vira textura `grad` e vai para o objeto.
- **Emulador:**
  - `TEXROOM sala=1 texturas=4 carregadas=4`;
  - `TEXDRAW OK ... tri com textura na tela=177 de 183`;
  - a imagem `tools/verify/saida/jogo_quadro_240.png` mostra tijolo, ladrilho, pedra e madeira.

## Limites

- Modelos importados com UV própria (glTF/OBJ) usam a projeção em caixa; a UV do arquivo ainda não é lida.
- Personagens (jogador e inimigos) continuam com cor por face.
- A neblina sobre a textura só escurece ou clareia (a cor de modulação vai para a cor da neblina).
- Uma textura por objeto; textura diferente por face fica para depois.
- A VRAM das texturas é a mesma para todas as salas (cada textura tem lugar fixo); a sala só escolhe quais carregar. Trocar texturas da VRAM entre salas fica para a etapa D.

## Texturas padrão livres (CC0)

No painel de textura do Viewport, **📦 Texturas CC0...** abre os pacotes prontos para o PS1, guardados no repositório em `tools/texture_packs/<pacote>/` (TIM + `pacote.json` + `LICENCA.txt`):

| Pacote | Texturas | Formato | Autor |
|---|---|---|---|
| Protótipo | 28 | 32×32, 4 bits | "Prototyping Textures 32x32" (CC0) |
| Papel PSX | 42 | 32×32, 4 bits | "PSX Paper Textures 32x32" (CC0) |
| Estradas | 96 | 64×64, 4 bits | Kenney (CC0) |
| Arbustos | 5 | 64×64, 8 bits, fundo transparente | Nobiax (CC0) |

Clique numa textura: ela é copiada para `assets/textures/` do projeto (com o rótulo em `assets/textures/rotulos.json`) e aplicada nos objetos escolhidos. **➕ Pôr o pacote inteiro** copia todas e mostra o custo de VRAM (cada textura da pasta do projeto ocupa VRAM no jogo). As texturas sem licença escrita na documentação externa (casca de árvore, tijolos, terra, grama) não entram.

Para gerar os pacotes de novo a partir da documentação externa (só quem tem a pasta):

```bash
ps1cli texturas gerar-pacotes
```

## Dithering na Prévia PS1

O jogo desenha com dithering ligado (o GPU pontilha os polígonos com degradê ou textura antes de cortar para 15 bits). A Prévia PS1 faz o mesmo com a tabela do console (−4..+3 por pixel, posição x & 3, y & 3; não é a matriz de Bayer 0..15) e só nesses polígonos (os lisos e as linhas não são pontilhados). Liga e desliga em **Inspetor de Modelos → RENDERIZAÇÃO → Dithering (PS1)**.
