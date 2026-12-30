# A revisão do código pelos agy (FR7, noite de 20 para 21/11/2026)

O pedido do usuário (20/11, "Faça!" no FR7): os agentes agy revisam o código das duas engines de noite e o Claude
confere cada achado. Pela regra 18, os agy não escrevem código: só leem e apontam; o conserto é do Claude Code.

## Como rodou

- 7 contas (conta1 a conta7), cada uma com um grupo de arquivos:
  - **PS1:** os arquivos de A a F, os de G a P, e o `main.c` com os do render e do som;
  - **PS2:** o `mundo.c` sozinho; o `main.c` e o `script.c`; os leitores e a VU1; o som, a rede e o cartão.
- **A primeira rodada não leu nada.** No modo "só leitura", o agy sem ninguém olhando recusa até ler arquivos, e as 7
  voltaram vazias em 20 s.
- **A segunda rodada** foi numa **cópia** do código (no rascunho da sessão), com a permissão de edição. Assim, se algum
  agy mexesse num arquivo, mexeria só na cópia, nunca no projeto. A cópia foi conferida no fim (os arquivos iguais aos de
  antes).
- O cppcheck ficou de fora: baixá-lo precisa do sim do usuário.
- Cada achado vem com o arquivo, a linha, a prova, a severidade e a confiança que o agy deu; o Claude abriu o código e
  marcou **real**, **real, mas não acontece com dados válidos** ou **falso**.

## Os achados e o que foi feito

| Conta | Achado do agy | A conferência | O que foi feito |
|---|---|---|---|
| conta2 | `engines/ps1/src/input_map.c:44`: divisão por zero com a zona morta 127 | Real, mas não acontece com dados válidos: o Studio limita a zona morta a 60% (76 de 128) | A conta sai antes com a zona morta no fim do curso |
| conta2 | `engines/ps1/src/input_map.c:200`: `Input_ButtonName` sem conferir o limite da ação | Real: o `Input_Binding` confere e ele não | O mesmo limite |
| conta2 | `engines/ps1/src/ps1_libgte.c:122`: `RotTransPers3` usa o `p` sem conferir se é nulo | Real (o `RotTransPers` confere); nenhum arquivo da engine chama hoje | O resultado vai por uma variável local e só depois para o `p`, se houver |
| conta2 | `engines/ps1/src/ps1_libgte.c:275`: o `IntSqrt` começa no bit 30 | Real: erra a raiz a partir de 2^32 (uma distância de uns 64 m); o `GTE_SetLookAtMatrix` usa e nenhum arquivo da engine o chama hoje | Começa no bit 62 |
| conta1 | `engines/ps1/src/cutscene.c:126`: divisão por zero com o `video_hz` 0 | Real, mas não acontece: o laço passa o `VideoHz()`, que é 50 ou 60 | Sem a frequência, o tempo da cena não anda |
| conta3 | `engines/ps1/src/main.c:2656`: `FIX16_TO_INT(px * 1024)` estoura a partir de 32 m da origem | Real: a multiplicação passa de 31 bits e o sinal vira (o jogador desenhado do outro lado) | `px >> 6`, o mesmo resultado sem o estouro |
| conta3 | `engines/ps1/src/main.c:5432`: o mesmo estouro nas áreas do roteiro | Real (as áreas vão até 31 m, então só fora delas) | `>> 6` |
| conta3 | `engines/ps1/src/main.c:2764`: a primitiva da porta sem conferir o fim do pool | Real (o pool tem 128 KB e o resto do desenho confere; a porta não) | Confere antes |
| conta3 | `engines/ps1/src/scene_manager.c:379`: o escurecer da transição sem conferir o fim do pool | Real (a função não recebe o tamanho do pool) | O `main.c` confere antes de chamar |
| conta3 | `engines/ps1/src/vibra.c:23`: as variáveis do VBlank sem `volatile` | Real: o `no_vblank` e o laço leem e escrevem as mesmas | `volatile` |
| conta7 | `luta_rede.c:205`: um pacote da luta pela rede com o quadro negativo dá índice negativo (escreve antes do vetor) | Real: o dado vem da rede | O quadro negativo é recusado |
| conta7 | `voz.c:70`: a voz trocada enquanto a thread lê o disco: a leitura antiga anda o `s_lido` e marca o anel da nova | Real, numa janela pequena (a geração era conferida só depois) | O `LerPedaco` recebe a geração e confere antes de mexer no estado |
| conta7 | `mpeg.c:265`: a imagem e a cadeia para a VRAM contadas pelo lado cru, e o laço anda em blocos inteiros de 16 | Real com um lado fora do múltiplo de 16 (os vídeos de hoje são múltiplos) | Os lados vão para o múltiplo de 16 de cima (no `Abrir` e na guarda do `Fechar`) |
| conta7 | `mpeg.c:281`: sem memória para o fluxo, a imagem, o decodificador e a cadeia não voltam | Real (a falha da cadeia, logo acima, devolvia) | Devolve tudo |
| conta7 | `video.c:51`: na falha dos cabeçalhos do Theora, o `setup` não é liberado | Real | `th_setup_free` antes de sair |
| conta4 | `mundo.c:4408`: o buffer da textura do teste de recarga fica no caminho da VRAM | Real, só no autoteste, e a próxima recarga já liberava | Liberado no fim do teste |
| conta4 | `mundo.c:5117`: com `ps2.velocidade(0)`, a raiz do clipe divide por zero (NaN na posição e na matriz da VU1) | Real (a velocidade 0 é aceita) | Parado, o jogador não anda pela raiz |
| conta4 | `mundo.c:5277`: a água com 0 colunas ou fileiras | Falso: o `agua.c` garante pelo menos 1 de cada, e os outros caminhos põem números fixos | Nada |
| conta5 | `script.c:451`: `ps2.osso_ponto` sem conferir o mundo | Real | Sem o mundo, não devolve nada |
| conta5 | `script.c:2820`: `ps2.vida_hud` com o primeiro item negativo estoura o vetor na pilha | Real (o número vem do script) | O primeiro negativo dá o erro do Lua |
| conta5 | `main.c:3417`: o buffer do vídeo de abertura que falhou na leitura não volta | Real | Liberado antes da próxima tentativa |
| conta6 | `fisica.c:127`: a cápsula gira o corpo antes de conferir se ele é nulo | Real (só sem memória) | O giro só com o corpo |
| conta6 | `orwf_txd.c:276`: as texturas com paleta não conferem a linha do arquivo | Real (os outros formatos conferem) | A mesma conferência |
| conta6 | `pacote.c:110`: `verts * 24` estoura com um arquivo falso e passa pela conferência | Real | A conferência pela divisão (nos dois leitores) |
| conta6 | `personagem.c:271`: clipe com 0 quadros e laço divide por zero | Real com um arquivo falso | A conta só com quadros |
| conta6 | `rw_txdps2.c:86`: o desfazer do arranjo supõe a largura em potência de 2 e a altura em múltiplo de 4 | Real com um arquivo falso | A textura fora disso é recusada com o motivo |
| conta6 | `terreno.c:132`: o retângulo todo além da grade lê fora do vetor | Real | O começo também preso na grade |

**No total:** 27 achados; 25 reais (5 deles não acontecem com dados válidos, mas o conserto custa uma linha), 1 falso e 1
real só no autoteste. Todos os consertos foram feitos pelo Claude Code, levados às duas demos do PS2 e compilados.
