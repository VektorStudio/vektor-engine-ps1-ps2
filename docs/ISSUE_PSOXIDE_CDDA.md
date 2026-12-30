# Texto da issue para o PSoXide (DT-86)

A música em faixa de áudio do CD (CD-DA) não anda no emulador PSoXide, e o mesmo disco toca no DuckStation (ver
[TESTE_NO_PSOXIDE.md](TESTE_NO_PSOXIDE.md)). O erro é do emulador deles, não do nosso jogo. Este arquivo tem o texto
pronto para o usuário abrir uma issue no GitHub do autor, se quiser.

**Nada foi publicado.** Abrir a issue é decisão do usuário (ela fica pública e no nome dele). O endereço é
<https://github.com/EBonura/PSoXide-emulator/issues/new>.

## Como mandar

1. Entre no GitHub com a sua conta e abra o endereço acima.
2. No **título**, cole a linha "Título" abaixo.
3. No **corpo**, cole tudo o que está dentro do bloco "Corpo (em inglês)". O autor escreve em inglês; a tradução para
   conferir está logo depois.
4. Anexe a foto [imagens_psoxide/casa_no_psoxide.png](imagens_psoxide/casa_no_psoxide.png) se quiser (mostra que o
   jogo roda; o problema é só o som da faixa de áudio).
5. Se o autor pedir o disco, **não mande a ISO da CasaFechada sem pensar**: ela tem as músicas do seu projeto. Dá para
   gerar um disco pequeno só com uma faixa de tom (o `CDDATEST` do MeuJogoPS1 grava uma) e mandar esse.

## Título

```text
CD-DA audio tracks do not play: GetlocP position stays still after CdlPlay (same disc works in DuckStation)
```

## Corpo (em inglês)

```text
Hi! Thanks for PSoXide, the BIOS-free boot path is great: our homebrew games (PSn00bSDK) boot and pass almost all
of their self-tests on it.

The only failures are with CD-DA (Red Book audio tracks).

**Emulator version**
- PSoXide-emulator commit 10ef4f11cb5a0ee2f915d33a1c7fe1e72a708395 (2026-10-12), built with the pinned
  toolchain (nightly-2026-03-25), `cargo build --release -p frontend`, on Windows 11.
- SDK components at the revision from components.lock.json (77ee36e).

**Disc**
- One BIN + CUE, MODE2/2352 data track 1 followed by audio tracks 2..8:

    FILE "game.bin" BINARY
      TRACK 01 MODE2/2352
        INDEX 01 00:00:00
      TRACK 02 AUDIO
        INDEX 00 05:09:63
        INDEX 01 05:12:00
      TRACK 03 AUDIO
        INDEX 00 07:25:64
        INDEX 01 07:28:00
      ... (tracks 04 to 08 in the same layout)

**Steps**
1. frontend.exe launch --path game.cue --steps 3000000000 --guest-debug-log --dump-hash
2. The game does, for track 2:
   - CdlGetTD (track 2) to find the start,
   - CdlSetmode with CdlModeDA | CdlModeAP,
   - CdlSetloc to the INDEX 01 of the track,
   - CdlPlay with no parameter (play from the Setloc position),
   - waits ~3 s (VSync), reading CdlGetlocP every 10 frames, then reads CdlGetlocP twice, 30 frames apart.

**Expected** (what DuckStation and real hardware do)
- CdlGetlocP reports track 02, index 01, and the relative position grows between the two reads
  (DuckStation: 3 -> 40 sectors after 30 frames). The audio is heard.

**What happens in PSoXide**
- The relative position does not move: 0 -> 0. The absolute position also stays the same between reads
  (for example LBA 23639 -> 23639 for track 2, 33600 -> 33600 for track 3, 43650 -> 43650 for track 5).
- For two of the tracks the position read fails (-1).
- No audio is heard.
- The guest log shows, around the CD-DA test:

    drive error, status=0x03, code=0x00
    PS1ENGINE:CDDATEST SKIP disco sem a faixa de tom 9
    drive error, status=0x03, code=0x00
    PS1ENGINE:MUSICTEST FAIL 7 faixas, 2 salas, faixa 2 tocou (0->0)
    CdSync() timeout
    PS1ENGINE:CDDA faixa 2 ausente no disco

  (The first "drive error" is expected: the game asks CdlGetTD for track 9, which this disc does not have.
  The second one comes from the CD-DA play path and does not happen in DuckStation.)

**What works**
- XA-ADPCM music (read as data) plays fine on PSoXide with the same game code.
- The same BIN/CUE passes all three CD-DA tests in DuckStation.

**Possible area** (only a guess from the outside)
- CdlPlay without a parameter after CdlSetloc on an audio track, and/or CdlGetlocP (subchannel Q) while
  playing audio.

I can build a small test disc (data track + one short tone track) if that helps.
```

## A mesma coisa em português (para conferir o que vai no texto)

- **Saudação:** obrigado pelo PSoXide; os nossos jogos caseiros (PSn00bSDK) dão boot sem a BIOS e passam em quase
  todos os autotestes.
- **Versão:** o emulador no commit `10ef4f1…` de 12/10/2026, compilado com o Rust travado pelo projeto, no Windows 11;
  as pastas do SDK na revisão do `components.lock.json` (77ee36e).
- **Disco:** um BIN e um CUE, a faixa 1 de dados e as faixas de áudio 2 a 8 (o CUE copiado acima).
- **Passos:** o jogo pede o começo da faixa 2 (`CdlGetTD`), liga o modo de áudio com a repetição no fim
  (`CdlModeDA | CdlModeAP`), põe o leitor no começo da faixa (`CdlSetloc`), manda tocar sem parâmetro (`CdlPlay`) e lê a
  posição pelo subcanal Q (`CdlGetlocP`) duas vezes, com meio segundo entre elas.
- **O que esperava:** a faixa 2, índice 1, e a posição andando (no DuckStation: de 3 para 40 setores), com o som.
- **O que acontece:** a posição não anda (0 → 0; a absoluta também fica parada, por exemplo 23639 → 23639); em duas
  faixas a leitura falha (-1); não sai som; o registro mostra `drive error` no caminho do CD-DA (o 1º `drive error` é
  normal: o jogo pede a faixa 9, que esse disco não tem).
- **O que funciona:** a música XA, e o mesmo disco no DuckStation passa nos três testes de CD-DA.
- **Onde pode estar:** o `CdlPlay` sem parâmetro depois do `CdlSetloc` numa faixa de áudio, ou o `CdlGetlocP` durante o
  áudio (só um palpite de fora).
- **Oferta:** fazer um disco pequeno de teste (dados e uma faixa de tom curta), se ajudar.

## De onde vieram os números

- O registro do jogo no PSoXide: o teste manual de 12/10/2026 (a saída fica fora do projeto, na pasta de teste do
  PSoXide citada em [TESTE_NO_PSOXIDE.md](TESTE_NO_PSOXIDE.md)).
- O caminho do CD-DA no jogo: `projects/CasaFechada/src/cd_audio.c` (`cd_play_from`, `CDAudio_GetPosition`) e os testes
  `MUSICTEST`, `SOUNDROOMTEST` e `CDDATEST` em `projects/CasaFechada/src/main.c`.
- O resultado no DuckStation: `python tools/verify/verify.py emulator --project CasaFechada`.
