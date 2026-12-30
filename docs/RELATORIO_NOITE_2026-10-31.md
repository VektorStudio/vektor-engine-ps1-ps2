# Relatório da noite de 31/10/2026: Hollow Creek, lanterna do PS1 e limpeza

Pedido: carros adequados no Hollow, lanterna e visão mais curtas para poupar o PS1, dívidas, otimizar a engine, limpar o
código do Hollow (só ele) e propor o que melhora o desenvolvimento de jogos de PS1 e PS2. Tudo abaixo passou pelo gate
(`tools/verify/verify.py`), com a saída real citada em cada commit.

## Commits da noite

| Commit | O quê |
|---|---|
| `0a0624f5` | Carros do pacote PSX Style Cars (CC0), lanterna de 4,5 m, neblina de fora em 9 m, textos sem "Ford" |
| `811939bd` | Lanterna do PS1 mais barata com o mesmo resultado (nos 3 jogos) |
| `4850c1c9` | Ferramentas do Hollow mais limpas e os arquivos C gerados em dia |
| `80055475` | As dívidas DT-440 a DT-442, o manual e este relatório |
| (o último) | Ids estáveis nos objetos da biblioteca |

## 1. Os carros do Hollow Creek

**Para que serve.** O carro dos jornalistas na valeta abre a história; o carro do Otis é o da fuga do Final A.

**Necessidade e motivo.** Os dois eram caixas soltas (o corpo flutuando sobre 4 rodas quadradas; a "Ford 78" nem tinha
roda). O modelo que eu fiz por código foi reprovado. O pacote que você baixou (PSX Style Cars, de GGBotNet) tem licença
**CC0 1.0** (conferida na página do autor): pode vender o jogo sem pedir nada.

**Implementação.**
- Biblioteca: `biblioteca/pacotes/GGBotCars` com `Car3` (hatch, cortado para 220 triângulos) e `Car5` (sedã, 180), na
  escala real (o pacote vem com escalas diferentes: o autor avisa). O corte foi conferido em imagem a cada nível: em 130 o
  hatch perde uma roda e em 100 amassa; em 180 o sedã continua inteiro.
- `ferramentas/ambientacao.py`: o lugar `"fixo:x,z,giro"` põe o objeto no ponto da história, assentado na média do chão
  embaixo das rodas e **inclinado pela rampa** (no quintal a traseira afundava 17 cm). Ele vem antes do resto da sala, que
  desvia dele.
- Textos: "CAMINHONETE FORD 78" virou "O CARRO VELHO DO OTIS" (e "CHAVE DO CARRO", "O CARRO ROMPEU A CERCA"...), em
  português e inglês. A marca Ford saiu, o que também tira um risco de marca registrada num jogo à venda.
- O carro queimado (Car6) não coube no orçamento do quintal e ficou fora.

**Dificuldade: média.** O difícil não foi o modelo, foi o orçamento do PS1 (ver a seção 2).

**Precisão.** Pneus entre −0,7 e +4,7 cm do chão; os testes do jogo inteiros (robô de QA, navegação, lanterna, luzes).

## 2. O orçamento da estrada e a lanterna mais curta

**O problema medido.** O jogo começa com a lanterna acesa a 5 m de onde o carro estava. Com o hatch de 220 triângulos
ali, o desenho com a lanterna foi a **653 linhas** (o quadro de 30 fps tem **526**). Cada triângulo iluminado pela
lanterna custa a luz por vértice e a sombra.

**O que foi feito.**
- O carro foi para 14 m adiante, depois da corrente com estrepes (a história continua: a armadilha, o carro na valeta).
- O teste da lanterna (FLASHTEST) exige que ela clareie a imagem do começo em pelo menos 1%. Sem nada perto, só o asfalto
  escuro, dava 0,01%. Ganhou o **cavalete branco** da armadilha a 3 m (uma tábua e dois pés: 36 triângulos). Antes testei
  a placa (custava 60 linhas e clareava 0,6%) e o vidro no chão (a luz da mão bate de raspão no chão: não clareia).
- **Seu pedido:** lanterna 6 → **4,5 m**; neblina das áreas abertas 12 → **9 m** (o `room_render.c` não desenha nada
  além da neblina, então é corte de verdade), textura lisa depois de 6 m.
- A luz pontual da estrada foi para a lâmpada do poste da chegada, e a câmera fixa das áreas abertas (a dos testes e do
  Studio) foi para a borda da chegada: no canto, com a neblina em 9 m, ela só via névoa.

**Resultado (Hollow).**

| Medida | Antes da noite | Depois |
|---|---|---|
| Lanterna no começo (desenho com a lanterna) | 520 linhas | 440 (teto 486) |
| Pior quadro de jogo | 480 | 421 (teto 526) |
| Pior ponto do robô de QA | 485 | 473 (orçamento 500) |

## 3. A lanterna do PS1 mais barata (engine, nos 3 jogos)

**Para que serve.** A lanterna é o efeito mais caro do Hollow: luz calculada vértice por vértice e a sombra (o facho
tapado por paredes e móveis).

**Implementação (resultado idêntico, provado).**
- **O cone sem divisão.** A conta original divide `along² / d²` em todo vértice no cone (~36 ciclos no R3000). Agora
  "fora do cone" e "dentro do cone" saem por uma multiplicação de 64 bits (uma instrução); a divisão só fica na faixa da
  borda. A matemática é a mesma (q ≤ co2 ⇔ a2 < (co2+1)·d2), então os 12 pontos do FLASHTEST continuam iguais aos do
  Studio, e o C# não mudou.
- **A sombra só com as caixas do pedaço.** Antes, cada vértice no cone testava as 16 caixas de sombra. Agora, por pedaço
  da sala, monta-se uma máscara das caixas que encostam na caixa que junta a lanterna e o pedaço; o vértice testa só essas.
  É um filtro mais largo que o teste de cada vértice (com 4 unidades de folga para o centro arredondado do pedaço), então
  o resultado é o mesmo.

**Precisão.** Mesmo desenho; a sombra que custava 6 linhas no Hollow passou a 0. MeuJogoPS1 e CasaFechada aprovados no
emulador. As fotos de referência mudaram só no tempo da animação (o quadro ficou mais barato, então o quadro 240 pega a
Claire em outra pose, outra gota de chuva).

**Dificuldade: média.** O cuidado era não mudar nenhum número que o teste compara com o C#.

**O que ficou de fora:** DT-441 (a divisão da atenuação, a cor depois do recorte da tela, as raízes por pedaço).

## 4. Limpeza do código do Hollow (só ele)

**Como foi achado.** Uma auditoria (só leitura) contou chamadas de cada função em todo o repositório.

**O que mudou.**
- `ferramentas/comum.py`: as pastas e o ps1cli num lugar só (estavam copiados em 5 arquivos).
- Saíram a função morta da caixa de correio, o `if True:` que sobrou, um parâmetro sem uso e um `import` repetido.
- Os arquivos C gerados que ficam no git (`scripts_data.c`, `lang_data.c`...) ainda tinham "CAMINHONETE" e
  "FORD 78": o gate gera os dele numa cópia, então passava. Gerados de novo.

**Precisão.** O mundo gerado depois da limpeza é **byte a byte o mesmo** de antes (md5 das cenas, do `rooms.json`, do
`origem.json` e da lista da ambientação, sem os ids sorteados). Gates: pytools (117), docs, game, emulator, material e
origem aprovados.

## 5. As dívidas

Das abertas, quase todas esperam algo de fora do código:

| Dívida | Espera |
|---|---|
| DT-419 (gravar o CD pelo Studio) | um gravador de CD (este PC não tem) e CD-R para teste |
| DT-420 (atualizar ao vivo no console) | o console e um cabo serial |
| DT-431 (a tela de erro) | o teste no console de verdade |
| DT-434 (testes no GitHub) | você criar o repositório e escolher a licença |
| DT-170 (o personagem RenderWare do PS2) | a descrição do formato comprimido |
| DT-85 / DT-136 | feitas em parte; o resto pede equipamento |

Novas, registradas hoje: **DT-440** (o carro perto da chegada não cabe), **DT-441** (o que ficou da lanterna),
**DT-442** (restos do Hollow).

## 6. O que vale pôr na engine (PS1 e PS2)

Em ordem do que mais ajuda a fazer jogo, com o tamanho (P/M/G):

1. **Gate rápido por sala (PS1 e PS2) — M.** Hoje cada medida custa ~8 minutos (o jogo inteiro no emulador). Um modo
   "medir esta sala" (carrega a sala, liga a lanterna, mede as linhas e sai) daria a resposta em ~1 minuto. Esta noite
   foram 9 rodadas de 8 minutos só para o carro.
2. **Orçamento por objeto no Studio — M.** Ao pôr um modelo, mostrar "custa ~X linhas com a lanterna nesta sala" (o custo
   por triângulo medido pelos autotestes). Evita descobrir no gate (DT-440, caminho 2).
3. **Lanterna nas entidades + LOD — M.** Hoje a lanterna só ilumina o cenário; as entidades já têm LOD automático
   (`MeshLod`). Com os dois, um objeto pesado pode ficar perto e ficar barato de longe (DT-440, caminho 1).
4. **Fotos de referência que não dependem do tempo — P.** Congelar a animação, a chuva e o monitor no quadro da foto: a
   foto passa a pegar só mudanças de verdade (hoje um quadro mais rápido "muda a foto").
5. **Ids estáveis nos objetos da biblioteca — P. ✅ Feito nesta noite:** o `ps1cli biblioteca por` passa uma semente
   (a cena e o lugar na lista) e os ids saem dela; o Studio continua sorteando. Duas rodadas do `gerar_mundo.py` dão
   agora os mesmos arquivos (o git só mostra o que mudou de verdade).
6. **Atlas das texturas da biblioteca — M.** Juntar as texturas de 64 px dos pacotes numa página da VRAM: menos trocas de
   página por quadro e menos espaço perdido.
7. **Oclusão nas áreas abertas — G.** Células do mapa que sabem o que veem (PVS): a neblina já corta longe, a oclusão
   cortaria atrás da casa e do celeiro.
8. **A biblioteca no PS2 — M.** O mesmo `ps1cli biblioteca`, com a textura de 128–256 px e mais triângulos para o
   orçamento da VU1; os pacotes CC0 servem aos dois consoles.
9. **Percurso do PS2 por sala — M.** A rodada de percurso do gate `ps2` medindo cada sala separada, como o robô do PS1.
10. **Testes no GitHub (DT-434) — M.** Quando houver o repositório: o build do C#, o `docs` e as ferramentas Python a cada
    envio; o emulador continua no PC.

Sugestão de ordem: 1, 4 e 5 primeiro (deixam todo o resto mais rápido de provar), depois 2 e 3.
