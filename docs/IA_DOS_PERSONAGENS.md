# IA dos personagens (scripts `.ps1ia`)

Cada personagem (monstro, animal, pessoa) pode ter a sua IA escrita num arquivo de texto, `ia/<nome>.ps1ia`, em vez de usar a IA fixa do motor.

O caminho é este:
- **Studio:** você escreve o script na aba **🧠 IA**.
- **Build:** o F5 transforma o script em bytecode (`src/ai_data.c`).
- **Jogo:** uma máquina virtual pequena no PS1 (`ai_vm.c`) roda o bytecode para cada inimigo.

Personagem sem script continua com a IA de sempre: vigiar, perseguir, atacar.

## Por que esta linguagem (a análise)

A pergunta era: qual a melhor linguagem para a IA fazer contas de matemática e geometria e rodar **dentro do PS1**? As opções e o que pesou:

| Opção | Contra no PS1 | Decisão |
|---|---|---|
| **C direto** (escrever a IA no código do jogo) | Rápido, mas exige recompilar o motor e saber C; um erro trava o console | Continua sendo a IA "de sempre" |
| **Lua / JavaScript / Python** | Precisam de números de ponto flutuante (o R3000A não tem unidade de ponto flutuante: cada conta vira dezenas de instruções), de coletor de lixo (pausas no meio do jogo) e de centenas de KB de RAM só para o interpretador. Você já tinha recusado Lua | Fora |
| **Árvore de comportamento em JSON** | Boa para editor visual, mas não faz conta, e cada nó vira um objeto na RAM | Fora |
| **Linguagem própria → bytecode** (esta) | Do tamanho exato do problema | **Escolhida** |

Por que a linguagem própria é a mais adequada:

1. **Inteiros em ponto fixo, como o hardware.** A GTE do PS1 trabalha com inteiros (1,0 = 4096). Aqui as distâncias vão em unidades do mundo (1 m = 1024), o tempo em ms e os ângulos em graus inteiros. `8m` vira 8192 na compilação. Nenhuma conta de ponto flutuante roda no console.
2. **Máquina de estados.** É o modelo clássico da IA de jogos de PS1 (Resident Evil, Silent Hill, Metal Gear): o inimigo está num estado (vigiar, perseguir, atacar, fugir) e cada estado decide, a cada quadro, o que fazer e para qual estado ir. É fácil de ler e de depurar.
3. **Memória fixa e tempo garantido.** Cada inimigo tem 8 variáveis, uma pilha de 16 valores e no máximo 256 instruções por quadro. Não há laços para trás nem alocação de memória, então um erro no script **não trava o jogo**: no pior caso, o estado é cortado naquele quadro.
4. **Determinismo provado.** O Studio tem a mesma VM em C# (`AiCompiler.Tick`). O build grava, junto com o bytecode, 48 quadros de "sensações" e o que o Studio decidiu em cada um. No emulador, o **AIVMTEST** roda o mesmo bytecode no PS1 e compara quadro a quadro: estado, movimento, correr, olhar, atacar, girar, clipe, som e sinal. Se o PS1 interpretar diferente, o teste reprova.
5. **O motor faz o pesado.** O script só **decide**. Andar pela navegação (contornando pilares), não atravessar paredes, a física do voo, o golpe no quadro certo da animação e a recarga do ataque são feitos pelo motor em C, iguais para todos.

## Como usar

1. Aba **🧠 IA**: escolha o personagem (os do `characters/` e os inimigos das salas).
2. **📄 Modelo** escreve a IA de sempre em script, como ponto de partida.
3. Edite e clique em **💾 Salvar e compilar**. Erros aparecem com o número da linha, e com erro nada é gravado.
4. Teste no **simulador**, à direita:
   - ajuste distância, ângulo, se vê, vida e alcance;
   - clique em **▶ 1 quadro (100 ms)** para ver o estado, a decisão e as variáveis;
   - essa é a mesma VM do PS1.
5. **F5** leva para o jogo. **🗑 Sem script** volta para a IA de sempre.

## A linguagem

Uma instrução por linha. `#` começa um comentário. Nomes sem acento.

```
personagem "Nome"        # de quem é esta IA (obrigatório, igual ao nome do personagem)
var nome = 0             # até 8 variáveis, antes do primeiro estado (cada inimigo tem as suas)
estado nome              # a IA começa no primeiro estado
  ...                    # o estado roda do começo ao fim a cada quadro da IA
```

**Controle**

| Escrita | O que faz |
|---|---|
| `se condição` … `senao` … `fim` | condição (pode ter um dentro do outro) |
| `ir estado` | troca de estado (o novo roda no próximo quadro; o `tempo` volta a 0) |
| `x = expressão` | muda uma variável |

**O que a IA lê**

| Nome | Valor |
|---|---|
| `distancia` | até o jogador, em unidades (compare com `8m`, `alcance`, `visao`) |
| `angulo` | onde está o jogador em relação para onde o personagem olha: 0 = na frente, −180..180 (o sinal diz o lado) |
| `ve` | 1 se o jogador está na distância de visão, a até 60° da frente e sem parede no meio (linha de visão pela colisão da sala, na altura dos olhos) |
| `vida`, `vida_max` | a do personagem |
| `vida_jogador` | a do jogador |
| `tempo` | ms desde que entrou no estado atual |
| `alcance`, `visao` | do perfil do personagem (Viewport 3D → Papel no jogo) |
| `animacao_acabou` | 1 quando o clipe atual (sem laço) chegou ao fim |
| `lanterna` | 1 com a lanterna do jogador acesa, 0 apagada (27/10). Ex.: o Otis do Hollow Creek ve a luz de longe e, no escuro, só percebe a Claire a 4 m |
| `ouviu` | o barulho do jogador que chegou aqui (Bloco 4, 29/10): 2 = um tiro (até 15 m, por 0,6 s), 1 = passos (correndo até 6 m, andando até 2,5 m), 0 = nada |
| `de_costas` | 1 com o jogador de costas para este inimigo (o emboscador ataca por trás) |
| `alerta` | 1 se um aliado da sala usou `alertar` há menos de 10 s (o bando que se avisa) |
| `aliados` | quantos outros inimigos vivos na sala |
| `cobertura` | a distância até a cobertura mais perto (uma caixa sólida de pé, de 1 m ou mais de altura e até 4 m de lado, a até 8 m); -1 sem nenhuma |
| `vaga` | E3: 1 se este inimigo tem a vaga de ataque de perto (com `vagas_ataque` na sala); sem a instrução, sempre 1 |
| `aleatorio(n)` | inteiro de 0 a n−1 (a mesma sequência no Studio e no PS1) |
| `abs(x)`, `min(a,b)`, `max(a,b)` | contas |

**Números:** `8m` (8 metros), `50cm`, `2s` (2000 ms), `300ms`, `90°`. Use ponto (`1.5m`) ou vírgula colada à unidade (`1,5m`). A vírgula solta separa os valores: `min(7,9)`.

**Contas:** `+ - * / %`, `< <= > >= == !=`, `e`, `ou`, `nao` e parênteses. A divisão é inteira; dividir por 0 dá 0.

**O que a IA faz**

| Ação | Efeito |
|---|---|
| `parar` | fica parado |
| `andar_para_jogador [correndo]` | vai até o jogador pela navegação e para na beira do alcance |
| `fugir_do_jogador [correndo]` | vira de costas para o jogador e anda |
| `andar_frente [correndo]` | anda para onde está olhando |
| `olhar_para_jogador` | vira para o jogador |
| `girar N` | gira N graus por segundo (negativo = outro lado) |
| `atacar` | ataca, se estiver no alcance e sem recarga: o golpe acerta no quadro do perfil |
| `agarrar` | ataca como o `atacar`, mas o golpe que pega vira o **agarrão** (Bloco 2, 29/10): o inimigo prende o jogador pela frente e, se ele não escapar apertando X ou correr, leva o dobro do golpe no fim |
| `arremessar` | o agarrão do chefe: o golpe vale o triplo e escapar pede o dobro de apertos |
| `alertar` | avisa os aliados da sala: a função `alerta` fica 1 para todos por 10 s (Bloco 4, 29/10) |
| `atirar` | o tiro de longe: vendo o jogador e até a `visao`, começa o ataque (o clipe "atacar"); no quadro do golpe, se ainda vê, acerta com 90% de perto até 30% no fim da visão, com o dano do perfil |
| `ir_para_cobertura` / `ir_para_cobertura correndo` | vai para trás da cobertura mais perto, do outro lado do jogador, e fica lá |
| `vagas_ataque N` | E3, o diretor de combate (o mesmo do `ps2.vagas_ataque`): no máximo N inimigos da sala atacam de perto. A vaga vai para quem chega a 4 m vendo o jogador e volta no golpe, no dano, na morte e sem visão; sem a vaga, o `atacar` de perto espera (o `atirar` não) |
| `rodear_jogador` / `rodear_jogador correndo` | E3: rodeia o jogador entre 2,5 e 4 m, de lado (quem espera a vaga) |
| `perseguir_entre_salas` | o perseguidor: se o jogador sair da sala nos próximos 3 s, ele entra pela mesma porta 3 s depois de o jogador chegar (com a vida que tinha) |
| `animar "clipe"` | toca este clipe do personagem no lugar do automático |
| `som ID` | toca um som da aba Sons, saindo da posição do personagem |
| `emitir N` | dispara `quando sinal N` nos [scripts de eventos](SCRIPTS.md) |

Se o mesmo quadro tiver duas ações de movimento, vale a última. Na hora de atacar, o motor toma conta até o golpe acabar. Ser atingido e morrer também são do motor.

## Exemplos

Todos os exemplos abaixo são compilados pelos testes (`AiDocExamplesTests`).

**Perseguidor que foge ferido** (o cão do MeuJogoPS1, `ia/cao_mons.ps1ia`):

```ps1ia
personagem "Cão monstro"
var fugas = 0

estado vigiar
  girar 15                          # cheira em volta
  se distancia < visao              # o cão ouve: não precisa estar de frente
    ir perseguir
  fim

estado perseguir
  se vida < vida_max / 4 e fugas < 1
    ir fugir
  fim
  se distancia <= alcance
    atacar
  senao
    se distancia > alcance * 3
      andar_para_jogador correndo
    senao
      andar_para_jogador
    fim
  fim
  se distancia > visao * 2
    ir vigiar
  fim

estado fugir
  fugir_do_jogador correndo
  se tempo > 3s
    fugas = fugas + 1
    ir perseguir
  fim
```

**Voador que circula e mergulha** (geometria: andar para a frente girando dá um círculo de raio velocidade ÷ giro):

```ps1ia
personagem "Corvo"

estado circular
  andar_frente
  girar 60                          # 60°/s: uma volta a cada 6 s
  se ve e distancia < 6m e tempo > 2s
    ir mergulhar
  fim

estado mergulhar
  andar_para_jogador correndo
  se distancia <= alcance
    atacar
    ir subir
  fim
  se tempo > 4s
    ir subir
  fim

estado subir
  fugir_do_jogador
  se tempo > 1500ms
    ir circular
  fim
```

**Emboscada** (fica imóvel até o jogador chegar perto e virar de costas):

```ps1ia
personagem "Aranha gigante"

estado emboscada
  parar
  se distancia < 4m e (angulo > 120 ou angulo < -120 ou distancia < 2m)
    ir bote
  fim

estado bote
  andar_para_jogador correndo
  se distancia <= alcance
    atacar
  fim
  se tempo > 2500ms
    ir recuar
  fim

estado recuar
  fugir_do_jogador
  se tempo > 1s
    ir emboscada
  fim
```

**Guarda em patrulha** (anda, vira 180° a cada 4 s; vê → alarme pelos scripts de eventos):

```ps1ia
personagem "Guarda"
var avisou = 0

estado patrulha
  andar_frente
  se tempo > 4s
    ir virar
  fim
  se ve
    ir alerta
  fim

estado virar
  girar 180                         # 1 s girando a 180°/s = meia volta
  se tempo >= 1s
    ir patrulha
  fim

estado alerta
  olhar_para_jogador
  se avisou == 0
    emitir 10                       # quando sinal 10 (eventos.ps1s): toca o alarme, tranca a porta...
    som ALERTA
    avisou = 1
  fim
  andar_para_jogador correndo
  se distancia <= alcance
    atacar
  fim
```

**Medroso** (não ataca: mantém distância e treme):

```ps1ia
personagem "Gato"

estado tranquilo
  parar
  animar "parado"
  se distancia < 5m
    ir assustado
  fim

estado assustado
  fugir_do_jogador correndo
  se distancia > 10m
    ir escondido
  fim

estado escondido
  olhar_para_jogador
  girar aleatorio(41) - 20          # treme um pouco para os lados
  se distancia > 14m e tempo > 3s
    ir tranquilo
  fim
  se distancia < 5m
    ir assustado
  fim
```

**Aparição** (some e reaparece ao acaso):

```ps1ia
personagem "Pessoa estranha"
var sorteio = 0

estado parada
  olhar_para_jogador
  animar "parado"
  se tempo > 2s
    sorteio = aleatorio(3)
    se sorteio == 0
      ir avancar
    senao
      se sorteio == 1
        som SUSSURRO
      fim
    fim
  fim

estado avancar
  andar_para_jogador
  se distancia <= alcance
    atacar
    ir parada
  fim
  se tempo > 1500ms
    ir parada
  fim
```

### Os comportamentos do Bloco 4 (29/10)

Os sensores `ouviu`, `de_costas`, `alerta`, `aliados` e `cobertura` e as ações `alertar`, `atirar`, `ir_para_cobertura` e
`perseguir_entre_salas` montam os cinco tipos de inimigo abaixo. Onde e quando ele aparece continua no perfil do inimigo
no Studio (ao entrar, pela proximidade, pela flag de um script — a emboscada ao pegar a chave é a flag que o script do
item liga).

**O bando que foge** (os bichos): pastam parados; o tiro ou um aliado assustado faz todos fugirem juntos.

```ps1ia
personagem "Corvo"
estado pastar
  parar
  se ouviu == 2 ou alerta ou distancia < 3m
    alertar
    ir fugir
  fim
estado fugir
  fugir_do_jogador correndo
  se tempo > 4000 e distancia > 12m
    ir pastar
  fim
```

**O caçador que avisa**: vigia; quando vê ou ouve o jogador, avisa o bando e persegue. O aviso faz os outros caçarem
também, mesmo sem ter visto.

```ps1ia
personagem "Cacador"
estado vigiar
  girar 20
  se ve ou ouviu > 0 ou alerta
    alertar
    ir cacar
  fim
estado cacar
  andar_para_jogador correndo
  se distancia < alcance
    atacar
  fim
  se distancia > visao e nao alerta
    ir vigiar
  fim
```

**O emboscador**: fica quieto e só ataca quando o jogador vira as costas perto dele.

```ps1ia
personagem "Emboscador"
estado esperar
  parar
  se de_costas e distancia < 5m
    ir atacar_por_tras
  fim
estado atacar_por_tras
  andar_para_jogador correndo
  se distancia < alcance
    atacar
  fim
  se nao de_costas e tempo > 1500
    ir esperar
  fim
```

**O armado**: atira de longe e, ferido ou com o jogador perto, corre para trás da cobertura.

```ps1ia
personagem "Atirador"
estado vigiar
  olhar_para_jogador
  se ve
    ir atirar_de_longe
  fim
estado atirar_de_longe
  olhar_para_jogador
  atirar
  se vida < vida_max / 2 ou distancia < 4m
    ir cobrir
  fim
estado cobrir
  ir_para_cobertura correndo
  se cobertura < 0
    fugir_do_jogador correndo
  fim
  se tempo > 3000
    ir atirar_de_longe
  fim
```

**O perseguidor**: segue o jogador de sala em sala (entra pela mesma porta 3 s depois).

```ps1ia
personagem "Perseguidor"
estado seguir
  andar_para_jogador
  perseguir_entre_salas
  se distancia < alcance
    agarrar
  fim
```

## Limites

| Item | Limite |
|---|---|
| Variáveis por personagem | 8 (inteiros de 32 bits) |
| Estados | 16 |
| Textos (clipes e sons) | 32 |
| Bytecode | 8 KB por personagem |
| Instruções por quadro da IA | 256 (passou disso, o estado é cortado e o simulador avisa) |

**Ritmo:** a IA roda no mesmo ritmo dos inimigos de sempre. Perto do jogador, a cada quadro; de 8 a 16 m, a cada 2; mais longe, a cada 4 ([LOD_IA_FISICA.md](LOD_IA_FISICA.md)).

**Contas grandes:** `distancia * distancia` passa de 2 bilhões a partir de ~44 m (um inteiro de 32 bits "dá a volta"). Compare distâncias diretamente (`distancia < 8m`), sem elevar ao quadrado.

## Prova

- **AIVMTEST (emulador):**
  - o primeiro script do projeto roda no PS1 com as 48 sensações do Studio e tem de decidir igual em todos os quadros;
  - o teste também mostra quantos estados foram visitados (o do cão passa pelos 3).
- **AISCRIPTTEST (emulador):**
  - o personagem do script, na sala de verdade, ataca o jogador;
  - com a vida baixa, entra no estado `fugir` e se afasta: medido de 1,3 m para 5,4 m em 1 s.
- **`AiCompilerTests`:**
  - unidades, precedência, `se`/`senao`, estados e tempo;
  - erros com a linha;
  - o sorteio igual ao do PS1;
  - o script do exemplo e a aba do Studio com o simulador.
- **`AiDocExamplesTests`:** todos os exemplos desta página compilam.
