# A água do mar e da praia como nos GIFs de referência, no PS1 e no PS2 (16/11/2026)

Pedido do usuário (16/11): "Poderia fazer uma física de água IGUAL A ESSA IGUALZINHA????", com dois GIFs de referência
(`Downloads/sea.gif`, a praia, 892 × 454, 221 quadros a 20 por segundo, 11 s; `Downloads/sea 1.gif`, o mar aberto,
870 × 434, 154 quadros, 7,7 s). **Os GIFs são do usuário** (16/11: "É meu esse gif de outro jogo que fiz em outra
engine e pra outro console!"): a areia, as cores e o desenho da espuma podem ser tirados deles (ou, melhor, dos arquivos
originais daquele jogo, se o usuário mandar). Os GIFs continuam fora do git; o que for usado entra como textura do jogo. Esta é a análise da regra 1 do `CLAUDE.md`. Nada
foi implementado: os itens entram na fila (bloco **AQ**) esperando o aval e a posição.

## 1. O que os GIFs mostram (estudado quadro a quadro)

As folhas usadas: a praia a cada 0,5 s, a faixa da beira a cada 0,2 s ampliada, o mar aberto a cada 0,5 s e o primeiro
plano do mar a cada 0,1 s.

1. **A espuma é uma máscara de baixa resolução presa no mundo, não na tela.** Os "pixels" da espuma são quadrados que
   encolhem com a distância e entortam com a perspectiva (losangos no chão): é uma textura pequena, com o filtro do vizinho
   mais perto (sem suavizar), deitada na água. A borda da espuma é um **pontilhado ordenado** (o xadrez de Bayer) também
   em espaço de textura: perto da borda, metade dos texels são espuma, mais para dentro todos.
2. **A espuma anda e muda de forma.** As manchas vêm do fundo para a praia e se desmancham: o limiar do ruído sobe e desce
   com o tempo e a textura desliza. Duas camadas deslizando em direções diferentes explicam o "desmanchar".
3. **As manchas grandes e brancas sólidas são a espuma grossa** (o miolo da mancha, acima de um segundo limiar); em volta,
   o pontilhado; o resto é água.
4. **A cor pela profundidade:** verde-água claro e transparente no raso (a areia do fundo aparece, com a mesma ondulação),
   verde-azulado escuro no fundo, quase opaco perto do horizonte.
5. **A beira:** a água encontra a areia numa linha de espuma fina e pontilhada que corre pela praia; a linha avança e recua
   um pouco (a onda subindo e descendo); a faixa logo acima da água é a **areia molhada**, mais escura, também com a borda
   pontilhada.
6. **O brilho do sol:** uma coluna de texels claros na água, na direção do sol, que cintila (aparece e some por pedaços).
7. **A geometria da água quase não se mexe:** a "onda" é toda da espuma e da cor; a superfície é quase plana, com uma
   ondulação leve.
8. **O resto:** a areia com ondulações (uma textura com sombra assada), o céu com névoa no horizonte e os morros ao longe.

**Conclusão:** não é simulação de fluido; é um conjunto de truques de textura e de cor que combina muito bem com o
console. O visual de "pixel grande e pontilhado" é justamente o que o PS1 e o PS2 fazem naturalmente.

## 2. O que as engines já têm

| | PS2 (`engines/ps2/modelo3d/src/agua.c`) | PS1 |
|---|---|---|
| Superfície | Um retângulo em grade (até 64 × 64) montado pela VU1: `y = A/2 (sen(kx x + t) + cos(kz z + 1,3 t))`, a crista mais clara; `ps2.agua(x, z, largura, profundidade, nivel, ...)` no Lua | Nada desenhado: só a superfície do chão "água" (o som dos passos, `SURFACE_AGUA`) |
| Transparência | Não (a cor única) | — |
| Espuma, beira, brilho | Não | — |
| Peças que ajudam | O terreno (a altura do fundo debaixo da água), a cor do terreno por regra (GP6: a areia molhada), as texturas por regra (GP5: a areia ondulada), a neblina, o bloom | A GTE, as texturas de 4 bits com a paleta (a paleta animada dá o limiar de graça), a semi-transparência, o terreno da regra 19 |

## 3. Como reproduzir cada coisa (os itens propostos, bloco AQ)

| Item | O quê | PS2 | PS1 | Tamanho |
|---|---|---|---|---|
| **AQ1** | **A espuma pontilhada.** Uma textura de 64 × 64 em 4 bits com o ruído periódico (o do GP5); o índice de cada texel já leva o valor do ruído mais o degrau de Bayer daquele texel. A **paleta animada** decide quais índices são espuma (branco), quais são espuma grossa e quais são transparentes: o limiar sobe e desce sem custo de CPU, e a borda sai pontilhada em espaço de textura, como nos GIFs. Duas camadas com o UV deslizando em direções diferentes. | Uma segunda passada na grade da água, com o teste de alfa | A mesma ideia: a CLUT animada e a cor 0 transparente; o UV deslizando pelos vértices | M |
| **AQ2** | **A cor pela profundidade e o raso transparente.** Em cada vértice da água, a profundidade (o nível menos a altura do terreno ali) dá a cor (verde-água → verde-azulado) e o alfa (raso transparente, fundo opaco). | O alfa e a cor por vértice, a mistura do GS | Sem alfa por pixel: o raso com a semi-transparência de 50% e o fundo opaco, ou o pontilhado de tela (o xadrez da beira dos GIFs, que é nativo do PS1) | M |
| **AQ3** | **A beira.** A linha de espuma onde a água encontra o terreno (a profundidade quase zero), avançando e recuando com uma onda lenta; a areia molhada pela cor do terreno (o GP6), com a borda pontilhada. | Na passada da espuma, pela profundidade do vértice | Idem, por vértice | M |
| **AQ4** | **O brilho do sol.** A faixa clara na direção do sol (o reflexo pela câmera e pela direção da luz) com a cintilação pela mesma paleta animada | A cor por vértice e os pontos claros da textura | Idem, mais simples | P |
| **AQ5** | **As ondas com a crista mais pontuda** (a onda de Gerstner no lugar do seno puro) e a ondulação leve dos GIFs | Muda a conta da VU1 (`VU1Motor_Agua`) e o `Agua_Vertice` | Pela GTE, numa grade pequena | M |
| **AQ6** | **A praia no gerador e a areia ondulada:** o GP1 ganha a praia (a rampa suave até o nível da água) e o GP5 ganha a areia com as ondulações | Studio e Core | Studio e Core | P |
| **AQ7** | **A prova:** o autoteste da água (a espuma muda com o tempo, a cor pelo fundo, a beira no lugar), a foto como na tela (regra 20), lado a lado com o quadro dos GIFs, e o FPS medido (PS2: 58 fps no `PERCURSO`; PS1: 30 fixos, até 26 nas quedas, regra 16) | gate `ps2` | gate `sala` e `emulator` | P |

## 4. "Igualzinha"?

- **O jeito (a técnica e o movimento): sim, nos dois.** A espuma pontilhada presa no mundo, o limiar animado, a cor pela
  profundidade, a beira e o brilho são exatamente o que esses consoles fazem bem.
- **No PS2 fica o mais perto:** ele tem o alfa por vértice e a mistura por pixel (o raso transparente igual).
- **No PS1 fica muito parecido, não idêntico:** o raso transparente vira o pontilhado de tela ou a semi-transparência
  fixa de 50%; o resto (a espuma, a paleta animada, a beira) é igual.
- **O conteúdo também:** os GIFs são do usuário, então a areia, as cores e a espuma podem vir deles (ou dos originais).

## 5. O que pode quebrar, os riscos e o custo

- **PS2:** a engine está congelada até o piloto rodar no console (a prioridade de 14/11). A água mexe na engine (`agua.c`,
  `vu1.vsm`): **fazer agora fura o congelamento — decisão do usuário.** O custo: a espuma é uma segunda passada na grade
  (até o dobro dos triângulos da água: 64 × 64 × 2 = 8.192); precisa ser medido no `PERCURSO` (58 fps).
- **PS1:** não há água hoje; é módulo novo na engine única (`engines/ps1`). O custo na CPU (a grade pela GTE) e no GPU (a
  segunda camada semi-transparente) entra no orçamento de 526 linhas do quadro de 30 fps; tem de ser medido no gate `sala`.
- **Nada no que existe muda de comportamento:** a água de hoje do PS2 continua como o padrão; a nova é ligada por sala.
- **Sem download, sem IA, sem toolchain nova.**

## 6. Ordem proposta

AQ6 (Studio, sem engine) → AQ1 e AQ2 (o coração do visual) → AQ3 → AQ4 → AQ5 → AQ7 em cada etapa. No PS2, só se o
usuário liberar o congelamento; no PS1, na engine única, na ordem da fila.

## 7. As medidas tiradas dos GIFs (16/11, para igualar pela medida)

Medidas no Python sobre os quadros (a espuma = luminância acima de 185 e pouca saturação), nos scripts do scratchpad da
sessão; os números são a referência da comparação lado a lado (o AQ7).

| Medida | Mar aberto (`sea 1.gif`) | Praia (`sea.gif`) |
|---|---|---|
| A água sem espuma, longe → perto | `#5f8175` → `#6f8172` → `#73806f` | a funda ao longe `#273c3d`; a rasa sobre a areia `#5d5546` |
| A espuma | `#bec0b1` (branco-acinzentado, não branco puro) | a mesma |
| A areia seca | — | `#936c4a` |
| O céu, alto → horizonte | — | `#959598` → `#9f9d9a` (a névoa clareia o horizonte) |
| Quanto da água a espuma cobre | média 25,4% (de 19,3% a 33,1%) | pouca, perto da beira |
| Como a espuma se mexe | **muda no lugar, não desliza**: 36% da espuma troca em 0,1 s, 78% em 0,5 s, toda em ~1 s (a melhor coincidência entre quadros é sempre o deslocamento zero) | anda mais de 12 px em 0,5 s, perto da beira (a linha da beira correndo) |
| O "pixel" da espuma perto da câmera | ~12 a 16 px de lado na tela (visto na folha ampliada), menor ao longe | — |

**O que isso diz para a engine:** a espuma do mar aberto é um limiar animado rápido (o ciclo de cerca de 1 s) sobre um
ruído preso na água, sem rolar o UV; quem anda é a linha da beira (a onda subindo e descendo na areia). A cor da espuma
fica em `#bec0b1`, e a cobertura média de 25% é a meta do limiar.

## 8. As decisões do usuário (17/11)

- **A física dentro da água, nos dois consoles:** boiar parado na superfície subindo e descendo com a onda, mergulhar até o
  fundo com o botão, nadar submerso com a resistência da água, voltar à superfície pelo empuxo, o fôlego, a correnteza
  e o fundo do mar como chão do mergulho (o AQ10 e o AQ12). O PS1 com a conta reduzida.
- **O PS1 sem transparência** ("no ps1 não precisa ser transparente ... coloque apenas uma textura fixa que não é
  transparente e que acompanhe a animação das correntezas"): a água do PS1 é opaca, com a textura deslizando na direção
  da correnteza e a espuma pela paleta animada; o AQ2 do PS1 (o raso transparente) sai. O PS2 continua com o raso
  transparente.
- **A cor da água do PS1** ("Um azul ciano ou azul mais escuro já resolveria!"): duas paletas prontas, **ciano** e
  **azul escuro** (o padrão), escolhidas por sala; a textura com um desenho leve no mesmo tom (para a correnteza se ver
  andando) e a espuma pontilhada por cima, que a sala pode desligar.
