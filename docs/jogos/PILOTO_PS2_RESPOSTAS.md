# O jogo piloto de PS2: as respostas do usuário (14/11/2026)

O jogo piloto é o primeiro feito do começo ao fim pelo fluxo de perguntas. É de PS2, em 3D, e a entrega é a ISO para rodar
pelo OPL no SCPH-90006. É a prioridade depois do P07 e do P08; a engine fica congelada até ele rodar no console.

| Pergunta | Resposta do usuário |
|---|---|
| O tipo de jogo | Terror |
| O lugar e a época | Uma cidade pequena, toda à noite (14/11: "com ambientação noturna"). As salas são lugares da própria cidade: a estrada da entrada, as ruas e os lugares onde ele procura a chave |
| O personagem principal | Um homem de 36 anos, de barba e com roupas comuns |
| O objetivo | Achar a chave do carro para sumir daquela cidade maluca e assombrada |
| O desafio | Um monstro que persegue, achar itens e fugir |
| O tom | Sério e assustador, triste e misterioso |
| A história | Um homem chega a uma cidade e o carro não liga mais. Ele apaga e acorda longe do carro, sem a chave no bolso. Procura a chave pela cidade, com o monstro aterrorizante atrás dele o tempo todo. Acha a chave, liga o carro e vai embora |
| A duração | 10 a 20 minutos, de 2 a 4 salas |

## O que vem depois (a ordem do piloto)

1. **A filosofia do jogo** (regra 10): a lore inteira, a época, o porquê da cidade, o monstro, o tom e o que nunca acontece.
   Fica em `projects_ps2/<Jogo>/FILOSOFIA_DO_JOGO.md`.
2. **O mapa do jogo** (regra 8):
   - as salas (o carro na estrada, a rua principal, um lugar onde a chave está, a volta);
   - os itens (a chave e o que leva até ela);
   - o monstro e onde ele aparece;
   - os sons.
3. **As imagens de conceito pelos agy (NanoBanana).** São na linguagem visual própria do jogo, nada do Hollow Creek (o jogo
   novo não usa arte de outro). Mostradas ao usuário para aprovar antes de virarem 3D.
4. **Os modelos 3D:**
   - o homem e o monstro estilizados, peça por peça (regra 14), na pose para o rig (regra 13);
   - o carro;
   - os prédios e as ruas, com relevo onde for de fora.
5. **O jogo na engine do PS2:**
   - as salas, o monstro que persegue (as entidades da engine), os itens, a chave, o final;
   - o Doppler no som do monstro (S3);
   - 58 fps no percurso (regra 5).
6. **O gate `ps2` e a ISO** no PC para o OPL, com as fotos da janela.
