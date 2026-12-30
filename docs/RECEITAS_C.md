# Receitas em C (para quem escreve código no jogo, pessoa ou IA)

A maior parte de um jogo se faz **sem C**:
- salas e objetos no Viewport;
- roteiro no `game_flow.json`;
- eventos no [eventos.ps1s](SCRIPTS.md);
- IA dos monstros nos [ia/*.ps1ia](IA_DOS_PERSONAGENS.md).

Quando for preciso C, estas são as chamadas prontas do motor, em `projects/<jogo>/src/main.c` ou num `.c` novo listado no `Makefile`. **Cada receita tem um autoteste** que roda no DuckStation e prova a função. Todas as funções citadas aqui são conferidas contra os cabeçalhos do jogo pelo `RecipesTests`. A lista completa sai de `ps1cli describe --json` (campo `runtimeApi`).

Regras do PS1 que valem em todo código:
- **Sem ponto flutuante** (`float`/`double` não compilam: `-D__NO_FLOAT__`). Use inteiros: 1 m = 1024 unidades, ângulos e frações em Q12 (4096 = 1,0).
- **Memória fixa:** nada de `malloc` no laço do jogo; use `static`.
- **Não edite** os `src/*_data.c`: o build gera de novo a cada F5.

## 1. Tocar um som

```c
Sound_Play("MENUOK");                    /* som da aba Sons (pelo id dela), no centro */
Sound_PlayAt("PASSOS", x, z);            /* sai da posição (unidades): volume e lado pela distância do ouvinte */
```

Prova: **SFXTEST**, **SPUGROUPTEST**.

## 2. Ler o controle

```c
if (Input_Pressed(&s_input, ACT_INTERAGIR)) { /* apertou agora (borda) */ }
```

As ações e os botões vêm da aba Controles (`controls.json`). Prova: **INPUTTEST**, **INPUTPLAY**.

## 3. Mostrar uma mensagem

```c
static const char *const lines[2] = { "A PORTA ESTA TRANCADA.", "PRECISA DE UMA CHAVE." };
Interaction_ShowMessage(lines, 2);       /* caixa embaixo da tela; o jogo espera fechar */
```

Prova: **ITEMTEST**, **VMTEST**.

## 4. Avisar os scripts de eventos

```c
Script_Post(SCRIPT_EV_SINAL, 7);         /* roda o "quando sinal 7" do eventos.ps1s */
```

Prova: **VMTEST**.

## 5. Criar um inimigo

```c
const CharModel *m = Character_Find("Cão monstro");
int i = Combat_SpawnEnemy(m, x, 0, z, 0, 4096);   /* malha lida do CD se precisar; IA do ia/*.ps1ia se houver */
```

Prova: **ENEMYTEST**, **AISCRIPTTEST**, **CHARLOADTEST**.

## 6. Trocar a música

```c
Music_PlayTrack(3);                      /* faixa do CD (music.json numera) */
```

Prova: **MUSICTEST**, **MUSICRESUME**.

## 7. Desenhar a sala

```c
ClearOTagR(s_ot[buf], OT_LENGTH);
uint32_t off = 0;
uint32_t tri = RoomRender_Draw(s_ot[buf], OT_LENGTH, s_prim_pool[buf], &off, PRIM_POOL_SIZE);
```

O laço principal já faz isto. Prova: **ROOMDRAW**, **CULLTEST**, **TEXDRAW**.

## 8. Trocar de sala

```c
if (SceneManager_PrepareRoom(2)) SceneManager_SwapArenas();   /* lê a sala 2 do CD e troca */
```

Os portais do `rooms.json` já fazem isto sozinhos, com a tela de carregamento. Prova: **PORTALTEST**, **LOADTEST**.

## 9. Texto com estilo

```c
const char *one[1] = { "CAPITULO 1" };
Text_DrawUse(ot, pool, &off, PRIM_POOL_SIZE, TEXT_USE_TITLE, one, 1, 120, true, ms);
```

Os estilos vêm da aba Fontes (`fonts.json`). Prova: **FONTTEST**.

## 10. Lanterna

```c
RoomRender_SetFlashlight(1, px, py - 1280, pz, fx, fz, range, cos_in, cos_out, 255, 236, 190);
```

O jogo já faz isto quando o roteiro tem lanterna. Prova: **FLASHTEST**.

## 11. Salvar no memory card

```c
GameSavePayload save = { 0 };
/* ...preencha... */
MemCard_SaveGame(0, &save);
```

Prova: **MCTEST**.

## 12. Tocar um vídeo

```c
Fmv_Play(0, NULL, NULL);                 /* o 1º do videos.json; depois recarregue a sala */
```

Prova: **STRTEST**.

## Como provar o seu código

```
ps1cli build projects/MeuJogo --json        # erros do GCC com arquivo e linha
ps1cli run projects/MeuJogo --json          # roda no DuckStation: os autotestes OK/FAIL/SKIP
python tools/verify/verify.py all           # o gate completo: o que vale como prova
```

Para um autoteste seu, imprima `PS1ENGINE:MEUTESTE OK ...` ou `FAIL` com `printf`. O `run` lista esse marcador junto com os outros. Ver [IA_CRIANDO_JOGOS.md](IA_CRIANDO_JOGOS.md).
