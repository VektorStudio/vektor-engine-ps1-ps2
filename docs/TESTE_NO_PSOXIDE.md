# Teste dos nossos jogos no emulador PSoXide

Teste feito em 12/10/2026, para saber se os jogos da Vektor Engine rodam num segundo emulador, que **não usa a BIOS da Sony**.

## O que foi feito

- **De onde veio:** o emulador do PSoXide ([EBonura/PSoXide-emulator](https://github.com/EBonura/PSoXide-emulator), GPL-2.0) foi baixado e compilado **fora do projeto**, em `<USER_HOME>\psoxide_teste`. Ele usou o Rust nightly travado pelo próprio projeto (`nightly-2026-03-25`) e levou 5 min para compilar.
- **Ajuste na preparação:**
  - A ferramenta de preparação deles (`make bootstrap`, `psoxide-link`) só compila no Linux, porque usa permissões de arquivo do Unix.
  - Por isso, as pastas do SDK na versão travada (`components.lock.json`, revisão `77ee36e`) foram copiadas à mão, no lugar dessa ferramenta. Em seguida, só o emulador foi compilado: `cargo build --release -p frontend`.
- **Nada no projeto:** nenhuma linha do PSoXide entrou no projeto, e o emulador não é distribuído com o Studio.
- **Como rodou:** sem janela e **sem BIOS**, porque ele tem um núcleo próprio no lugar da BIOS. O comando foi este:

  ```bash
  frontend.exe launch --path projects/<Jogo>/output/game.cue --steps 3000000000 --guest-debug-log --dump-hash --route-screenshot-dir fotos --route-screenshot-interval 600
  ```

  O texto que o jogo imprime (`PS1ENGINE:...`) sai pelo `--guest-debug-log`.

## Resultado

| Jogo | Boot | Autotestes | Tela |
|---|---|---|---|
| MeuJogoPS1 | ✅ `BOOT_OK`, quadros 60 a 240 | ✅ todos OK, nenhum FAIL; o único SKIP é o `CDDATEST`, porque o disco não tem a faixa de tom | sala com textura e a tela de título |
| CasaFechada | ✅ | ✅ todos OK, menos 2: `MUSICTEST FAIL ... faixa 2 tocou (0->0)` e `SOUNDROOMTEST FAIL CD-DA: 0 de 5` | sala de tijolo e madeira e "APERTE START" |

![MeuJogoPS1 no PSoXide](imagens_psoxide/meujogo_no_psoxide.png)

![CasaFechada no PSoXide](imagens_psoxide/casa_no_psoxide.png)

## As 2 falhas são do PSoXide, não do jogo

- **O mesmo disco no DuckStation passa nos três testes de música em CD-DA** (`python tools/verify/verify.py emulator --project CasaFechada`):
  - `MUSICTEST OK 7 faixas, 2 salas, faixa 2 tocou (3->40)`;
  - `SOUNDROOMTEST OK CD-DA: 5 de 5`;
  - `CDDATEST OK`.
- **A diferença:** no PSoXide, a posição da faixa de áudio (subcanal Q) não anda (`0->0`). Também aparecem avisos `drive error` do leitor.
- **A música XA não tem o problema:** ela é lida como dados, e o MeuJogoPS1 passa nos testes dela no PSoXide.

## O que isso prova

- **Sem BIOS:** os nossos jogos não dependem da BIOS da Sony para rodar. O caminho de inicialização, o CD, a GPU, a GTE, a SPU, o cartão de memória e o controle funcionam com a BIOS substituta do PSoXide.
- **Música do jogo:** quem quiser rodar no PSoXide deve usar música **XA**, e não CD-DA, até o PSoXide tocar faixas de áudio.
- **O teste oficial continua no DuckStation:** o gate `emulator`. Este teste foi feito uma vez, à mão, e não virou gate.
