# A fila H: a engine do PS1 mais profissional (27/10/2026)

Pedido do usuário: "Quais melhorias para tornar a engine profissional no desenvolvimento de jogos devem ser feitas?
Pesquise, procure, inove e revolucione!". A análise comparou com o que já existe (replay em `tape.c`, troca de assets ao
vivo, depurador, telemetria, linter, orçamento, robô, mapa de calor, tela de erro, versão, idiomas, troca de botões,
mundo sem carregamento, atlas) e com o que se usa fora (o PSoXide, o PCSX-Redux, engines com replay e testes
automáticos). Aval: "Aprovo todas as propostas H1 a H9, na ordem sugerida. Pode seguir sem perguntar, com gate e commit
por item", e depois: "Faça-as somente da engine de desenvolvimento de jogos de ps1!" (nada de PS2 nesta fila).

## O andamento

| # | O quê | Situação |
|---|---|---|
| H0 | O relatório de entrega saía sem as trocas de sala, a RAM e os triângulos | Feito: o log do build fica em `output/BUILD.log` (o `--sem-build` lê de lá), o JSON do gate é lido do último bloco, a entrega só é APROVADA com o gate do emulador e diz por que falta algo. Prova: a entrega do Hollow Creek APROVADA com as trocas, a Sound RAM e o plano |
| H1 | O planejador da Sound RAM | Feito: o teto do banco pelo eco das salas (Hollow Creek: 378 → 494 KB), a área de sala logo depois do banco, o eco que não cabe recusado, `SOUNDROOFTEST`, os maiores sons no log; entraram o coração (`CORAC`) e o armário (`ARMAR`) do esconderijo |
| H4 | O save com versão | Feito: o bloco `VERS` (a versão e a assinatura das salas) e a posição segura ao carregar (`SAVEVERTEST`). Os saves já tinham blocos com versão e checksum (achado nesta etapa: a análise dizia que não havia campo de versão; havia, por bloco) |
| H6 | O mapa da RAM de 2 MB | Feito: `RAM (mapa H6)` no log e `build/ram_mapa.txt` (as partes, os maiores arquivos e variáveis, a pilha) |
| H2 | A troca de sala mais rápida | Feito pela opção (a), escolhida pelo usuário: a leitura começa na porta e a música para ao tocar a porta. Hollow Creek 272 → 123 vblanks, referência 206 → 125. A compressão não foi feita (DT-433: ~4%) |
| H5 | O gate rápido | Feito: `verify.py rapido` (o roteiro do `emulator`, a CPU no Recompilador, a emulação sem limite, o CD acelerado). Não substitui o gate `emulator` |
| H3 | O teste de imagem | Feito: as fotos fixas do roteiro contra `tools/verify/referencias/<Jogo>/`, com `--atualizar-imagens` para aceitar uma mudança de propósito |
| H8 | A prova de que o jogo pode ser terminado | Feito: `ps1cli prova` e o log do build. O Hollow Creek passa (os 3 finais, nenhum beco, ~73 mil estados) |
| H7 | A captura de um quadro ("RenderDoc do PS1") | Feito: `captura.c` (com `-DPS1_CAPTURA_QUADRO=N`) e `tools/ps1debug/quadro.py` (o HTML passo a passo, a sobreposição, as mais caras) |
| H9 | Os testes no GitHub | **Não feito** (DT-434): o projeto não tem remoto no GitHub nem licença, e os testes do PS1 dependem do que fica neste PC |
