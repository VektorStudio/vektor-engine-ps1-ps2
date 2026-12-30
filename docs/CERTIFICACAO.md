# Certificação do build (BuildPS1)

Todo build gera `build/certificacao.txt` (tabela) e `build/certificacao.json` com **todas as auditorias numa tabela só**: Recurso | Tipo | Excedeu | Atual | Permitido | Nível.

## O que é auditado

| Tipo | Recurso | Limite |
|---|---|---|
| Sala | Processador pela vista do jogo, pior caso, neblina, carregamento, buffer de primitivas, personagens, peso por categoria (as regras de `Ps1Budget`, por sala) | 263 linhas por quadro, 6553 tri, 1500 tri por personagem, limites por categoria |
| Objeto | Orçamento declarado por objeto (`certificacao.json` → `Objetos`) | o declarado |
| Orçamento | Triângulos por sala (`Subsistemas.tri_sala`) | o declarado |
| Textura | Cada textura da biblioteca: formato, tamanho, potência de 2 ([UV_E_TEXTURAS.md](UV_E_TEXTURAS.md)) | ≤ 256, aviso acima de 128, 4/8 bits |
| Regra | O que o `ps1cli regras` acha fora do que está aqui: imagem pré-pixelada, borda semitransparente e o `regras_classicas.json` ([REGRAS_GRAFICOS_CLASSICOS.md](REGRAS_GRAFICOS_CLASSICOS.md)) | aviso; o declarado segue o perfil |
| Subsistema | RAM (do mapa do linker), VRAM das texturas, Sound RAM (efeitos e sustos), tamanho do disco | 2048 KB, 724 KB, 378 KB, 650 MB (ou o declarado: `ram_kb`, `vram_kb`, `spu_kb`, `cd_mb`) |

**Pior caso das salas:**
- Sala sem carregamento por raio: o pior caso é a sala inteira na tela.
- Sala com carregamento por raio: o pior caso é o que pode estar carregado ao mesmo tempo (as células perto do jogador mais as entidades).

## Perfis

| Perfil | Recurso acima do limite | O build |
|---|---|---|
| Desenvolvimento (padrão) | AVISO | segue |
| Certificação | ERRO | compila e gera o disco, mas sai reprovado |
| Distribuição | BUILD FALHOU | a auditoria roda antes de compilar e para o build; depois do link a RAM é conferida de novo |

Recurso perto do limite (acima de 80%, 75% na RAM) é AVISO em qualquer perfil.

Para escolher o perfil:
- **No Studio:** seletor ao lado do **⚡ Compilar (F5)**. Fica gravado no `certificacao.json` do projeto.
- **Na linha de comando:**

```bash
ps1cli build projects/MeuJogoPS1 --perfil certificacao
```

- **Por variável:** `PS1_BUILD_PROFILE`.

## certificacao.json (opcional, no projeto)

```json
{
  "Profile": "Certificacao",
  "Objetos": { "Mesa": 80, "Jogador": 300 },
  "Subsistemas": { "ram_kb": 1800, "vram_kb": 600, "spu_kb": 300, "tri_sala": 1500, "cd_mb": 600 }
}
```

## O orçamento medido no console (P4, 30/10)

Dois orçamentos só se medem no console, e o jogo pode declarar os dele no mesmo `Subsistemas`:

| Chave | O que é | Padrão | Quem confere |
|---|---|---|---|
| `linhas_quadro` | As linhas de vídeo do pior ponto do robô de QA (o quadro inteiro, no tempo do console). Um valor menor que o do hardware deixa uma margem de segurança | 263 (60 quadros/s) ou 526 (30) | `ROBOTEST` (o `quadro_lento`) |
| `pilha_livre_kb` | A folga mínima da RAM livre além da sonda de 8 KB do `STACKTEST`, na pilha do jogo que vai para o disco (11/11/2026: o gate `emulator` compila o disco do jogador, `make FINAL=1`, sem os autotestes, mede a pilha livre dele e a passa em `STACK_LIVRE_JOGO`; o build de teste, que leva os autotestes, só precisa do uso medido mais 4 KB, com a sonda cabendo) | 16 KB | `STACKTEST` |

O Studio grava os dois no `game_flow_data.c` (`g_OrcamentoLinhas` e `g_OrcamentoPilhaKb`; acima do hardware não passa). O gate `emulator` mostra, no fim, a folga do jogo em cada orçamento medido: as linhas do pior ponto do robô contra o orçamento, a pilha livre além da sonda e o tamanho do espaço dos personagens (ele é do tamanho do maior grupo de personagens de uma sala: cada clipe novo aumenta o espaço e tira da pilha). Exemplo do Hollow Creek: `"Subsistemas": { "linhas_quadro": 500 }` (5% abaixo do hardware).

## Resultado atual do MeuJogoPS1

- **Desenvolvimento:** passa, com 2 avisos de pior caso.
- **Certificação:** reprova, por um motivo verdadeiro. A **Sala 4 (Rua)** carrega até 1.332 triângulos juntos (raio de 12 m), cerca de 752 linhas por quadro, quase 3 vezes o limite.

Para passar:
- diminuir o raio de carregamento e a neblina;
- ou simplificar os objetos da rua;
- ou dividir a rua em duas salas.
