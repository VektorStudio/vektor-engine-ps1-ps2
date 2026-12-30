# Criando jogos de PS1 com IA (pela linha de comando)

Guia para um agente de IA (Claude, por exemplo) criar e testar um jogo sozinho, só com comandos verificados.

Cada comando abaixo tem `--json`: a saída é para outro programa ler, sempre em UTF-8, e o código de saída é 0 (deu certo) ou diferente de 0.

## O ciclo

```
1. ps1cli describe --json                          # o que a engine aceita (uma vez)
2. ps1cli new MeuJogo --modelo casa                # projeto que já compila e dá boot
3. editar os arquivos do projeto                    # dados primeiro; C só se precisar
4. ps1cli build projects/MeuJogo --json            # compila: erros com arquivo e linha
5. ps1cli run projects/MeuJogo --json              # roda no DuckStation e lê os autotestes
6. repetir 3–5 até não ter FAIL
7. python tools/verify/verify.py all               # a prova final (o gate completo)
```

## 1. `ps1cli describe --json`

O agente lê uma vez e sabe:
- **hardware:** RAM, VRAM, SPU, linhas por quadro, triângulos por quadro, resoluções; os mesmos números que o build usa;
- **formatos:** extensões aceitas e onde ficam;
- **projectFiles:** cada arquivo do projeto, para que serve, se existe neste projeto e qual documento explica;
- **languages:** as palavras exatas que os compiladores aceitam nos eventos (`eventos.ps1s`) e na IA (`ia/*.ps1ia`);
- **commands:** os comandos verificados;
- **runtimeApi:** as funções C do jogo, lidas dos cabeçalhos do próprio projeto, com o comentário de cada uma. Por isso nunca ficam desatualizadas.

## 2. O que editar (em ordem de preferência)

| Para | Arquivo | Documento |
|---|---|---|
| Salas, objetos, câmera | `scenes/sala_N.ps1scene.json` (o Studio grava; dá para editar o JSON) | [VIEWPORT_3D.md](VIEWPORT_3D.md) |
| Mundo: portais, neblina, luz, interações | `rooms.json` | [MANUAL_DE_USO.md](MANUAL_DE_USO.md) |
| Roteiro, abertura, resolução, lanterna | `game_flow.json` | [MANUAL_DE_USO.md](MANUAL_DE_USO.md) |
| Eventos (mensagens, itens, flags, sons) | `eventos.ps1s` | [SCRIPTS.md](SCRIPTS.md) |
| Comportamento dos monstros | `ia/<nome>.ps1ia` | [IA_DOS_PERSONAGENS.md](IA_DOS_PERSONAGENS.md) |
| Algo novo no motor | `src/*.c` | [RECEITAS_C.md](RECEITAS_C.md) |

Os arquivos `src/*_data.c` são gerados pelo build: não edite.

## 3. `ps1cli build --json`

O JSON tem `success`, `data` (executável, imagem de CD, RAM) e `errors`. Erro do GCC vem com `file`, `line`, `column` e `message`. Erro de dados vem com o arquivo e a linha, como `IA (ia/): cao.ps1ia: linha 7: ...` ou `Scripts (eventos.ps1s): linha 3: ...`. Corrija exatamente o que o erro diz e compile de novo.

## 4. `ps1cli run --json`

Compila (ou não, com `--sem-build`) e roda o CD no DuckStation até o quadro 240 do jogo, ou até os marcadores de `--until`. O prazo padrão é de 165 s, o mesmo do gate (a DT-406: com 60 s, os autotestes do começo e uma cena de abertura não chegavam ao quadro 240); `--seconds N` muda. O `run` para assim que chega. A saída traz:

| Campo | O que é |
|---|---|
| `emulator.ok` | deu boot, desenhou, nenhum `timeout` do SDK |
| `emulator.markers` | cada autoteste: `{"status": "OK"/"FAIL"/"SKIP", "detail": ...}` |
| `emulator.framebuffer` | pixels da tela, quantos foram desenhados, quantas cores |
| `emulator.tty` | o que o jogo imprimiu (`PS1ENGINE:...`) e os avisos do emulador |

**Um FAIL é um problema real.** O detalhe diz o quê: o `run` já achou assim que a última música de um disco media 70 setores a menos (DT-81, corrigido no masterizador).

`SKIP` quer dizer "não tem isso neste projeto"; não é aprovação.

A foto da tela (FBDUMP) só sai nos builds de teste do gate. Num build normal, o jogo fica na tela de título.

## Atualização ao vivo

Para ajustar uma sala vendo o resultado sem reiniciar o jogo:
1. `ps1cli vivo iniciar projects/MeuJogo` abre o emulador num modo de desenvolvimento.
2. Edite e rode `ps1cli vivo atualizar projects/MeuJogo --json` a cada mudança.
3. `ps1cli vivo parar` no fim.

Ver [ATUALIZACAO_AO_VIVO.md](ATUALIZACAO_AO_VIVO.md).

## 5. A prova final

`python tools/verify/verify.py all` é o gate completo:
- testes .NET e das ferramentas;
- build limpo do jogo e do runtime;
- ISO válida e assets;
- busca por sucesso simulado (antifake);
- DuckStation com todos os autotestes;
- documentação.

Só é "pronto" com `RESULTADO: APROVADO`.

## Regras que o agente deve seguir

- **Não invente valores** de hardware: use os de `describe` ou da documentação. Se faltar informação, pare e pergunte.
- **Inteiros sempre:** 1 m = 1024 unidades; frações e ângulos em Q12 (4096 = 1,0); tempo em quadros (60/s) ou ms. Nos scripts, use as unidades: `8m`, `2s`, `90°`.
- **Respeite os limites** do `describe`: triângulos por quadro, inimigos por sala, triângulos por personagem. O build e a regra de peso avisam antes.
- **Nunca escreva código que finja sucesso**: o gate `antifake` procura isso.

## Prova deste guia

- **`ps1cli run`:** usado na CasaFechada.
  - Primeira vez: devolveu 41 autotestes e um FAIL real (MUSICTEST, última faixa).
  - Depois do conserto: 41 autotestes sem FAIL.
- **`ps1cli describe`:** leu 366 funções de 29 cabeçalhos do MeuJogoPS1.
- **Testes:** `CliIaTests` (describe e o JSON), `RecipesTests` (as funções das receitas existem), `test_run_game.py` (a leitura dos marcadores).
