# A captura da tela e o gravador de sessões (PRDS12 e PRDS13, 28/11/2026)

## A captura (PRDS12)

A decisão do usuário (18/11): sem placa de captura; o próprio console lê a tela e manda pela rede. A externa saiu do
plano.

| Parte | Como | Classe |
|---|---|---|
| A tela da Central | o monitor do ES18: o GS reduz a tela em duas passadas (320x224 e 160x112, a média de 2x2 a cada passada), o EE lê só a área do modo e manda pela conexão TCP 4750 (`CENTRAL_PRDS.md`, "O monitor") | EXPERIMENTAL (o PCSX2) |
| O custo no console | o `monitor_ms` e o `monitor_pior_ms` da linha `PRDS:CENTRAL` (o relógio do EE em volta da leitura) | medido |
| O que chega ao PC | a linha `PC:CAPTURA` de cada tamanho, ao fim da conexão: os quadros, os quadros por segundo, os KB por segundo e os KB por quadro | medido |
| A tela de um jogo da engine | o leitor da tela do GS (`gs_leitor.c`) existe na engine; mandá-lo pela rede é código do `modelo3d/src` | NOT TESTED (a sessão principal) |
| O som (a SPU2) | ler a SPU2 pede um módulo de som no IOP; a Central não carrega nenhum | UNSUPPORTED na Central |

Os números do PCSX2 (o gate `central`, a linha "a captura (PRDS12)") são o ritmo do emulador. **Espera o usuário:** o
monitor ligado no SCPH-90006 (o passo 4 do roteiro da `CENTRAL_PRDS.md`).

## O gravador de sessões (PRDS13)

`tools/prds/sessoes.py`: uma sessão é a pasta `tools/prds/saida/sessoes/<nome>/` com o registro, os instantes de cada
linha (o `central_pc.py` grava o `.tempos` ao lado do registro), os quadros do monitor, a análise (o PRDS7) e o
`sessao.json` (a data, o commit, os ELF da pasta de jogos com o CRC32, as capacidades, o hardware e os alertas).

```powershell
python tools/prds/sessoes.py gravar tools/prds/saida/central_2026-11-28_101500.log
```

```powershell
python tools/prds/sessoes.py comparar tools/prds/saida/sessoes/A tools/prds/saida/sessoes/B
```

- **Reproduzir:** `reproduzir <sessão> --velocidade 4` solta as linhas no ritmo em que chegaram.
- **Comparar:** o FPS da Central, o ping, as medidas do hardware, os quadros lentos e as quedas, com a mudança em %.
- **Exportar:** `exportar <sessão> [--zip]` escreve o `relatorio.html` (os alertas, o hardware, os números, o monitor) e,
  com `--zip`, a pasta inteira.
- **No Studio:** o 📡 Console do PS2, "💾 Gravar a sessão" e a lista das sessões gravadas.

O vídeo e o áudio da sessão: o monitor grava só os últimos quadros (`monitor_*.png`), não um vídeo; o som não é
capturado (acima). Eles entram quando a captura do jogo existir.
