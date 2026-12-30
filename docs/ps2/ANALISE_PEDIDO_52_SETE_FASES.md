# Item 52 — O pedido "7 fases" (2026-10-17): o que entra e o que não entra

Pedido do usuário em 2026-10-17, com o aval condicionado: "coloque na fila e implemente **somente o que for necessário e
que não entre em conflito com o que já existe em ambas as engines e que rode dentro de ambos os consoles físicos**".
Cada parte foi conferida contra o código e o Anexo C do [DOCUMENTO_MESTRE_PS2.md](DOCUMENTO_MESTRE_PS2.md).

## Resumo

| Parte do pedido | Situação | O que acontece |
|---|---|---|
| 1.1 Capas e manuais (PS1 jewel case, PS2 Amaray) | **Já existe** (40a, 40b, 48a, 48b) | Nada novo. **Não entra:** guardar a tarja oficial da Sony, o logo "PlayStation 2" e o selo da ESRB dentro do Studio: são marcas registradas (decisão do 48a); o usuário põe o arquivo dele nas áreas reservadas |
| 1.2 Save incremental do inventário e ícone 3D que reage ao apagar | **Já existe** (40d, 40e no PS2, 48c no PS1) | A animação **dentro** do ícone (várias formas no `.icn`) é a DT-108, em andamento numa sessão. O PS1 não tem "checksum XOR" no save (o formato real da BIOS não tem; ver o bloco 7 das dívidas): não entra |
| 1.3 Spawns no 3D e o encaixe com guias "estilo Canva" | **Já existe** (41, 48d, 44) | Nada novo |
| 2.1 Luz assada com oclusão de ambiente e rebote de cor | **Parte existe** (49c no PS2: a luz e a sombra pelas caixas; a luz por pedaço do PS1) | **Novo (52a):** a oclusão de ambiente nos cantos e o rebote de cor, calculados no PC e gravados nas cores dos vértices, nas duas engines. Custo zero no console |
| 2.2 Lip-sync pelas falas | **Novo (52b)** | A tabela de visemas a 15 Hz tirada do `.wav` no build; no PS1 a boca por troca de UV ou pelo giro da mandíbula; no PS2 pelo morph da VU1 (depende da DT-102, em andamento) ou pela mandíbula |
| 2.3 Scripts visuais por nós | **Novo (52c)** | Um editor de nós no Studio que gera o que as engines já rodam: `.ps1s`/`.ps1ia` no PS1 e `jogo.lua` no PS2. Nada muda nos consoles |
| 2.4 A porta que recorta a parede | **Novo (52c)** | Arrastar a porta sobre a parede recorta a malha, cria o portal entre as salas, refaz a colisão e a grade de navegação. Tudo no Studio |
| 2.5 A mistura de animações, a inclinação nas curvas e o IK dos pés | **Parte existe** (o IK dos pés no PS2, `ik.c`) | **Novo (52d):** a mistura por velocidade e direção e a inclinação do tronco nas duas engines; o IK dos pés no PS1, se couber no tempo do quadro (medido no emulador) |
| 2.6 O som abafado atrás da parede e o reverb pela sala | **Parte existe** (o reverb por sala escolhido à mão, nas duas) | **Novo (52b):** o preset escolhido pelo tamanho da sala no build e 1 raio por som entre a fonte e a câmera para abafar atrás da parede |
| 2.7 A câmera com amortecimento, tremor, braço que não atravessa a parede e o modo foto | **Parte existe** (os trilhos e as zonas no PS2; a câmera acima do terreno, DT-110) | **Novo (52d):** o amortecimento e o olhar adiante, o tremor por "trauma", o braço que encosta na parede (as duas engines) e o modo foto na pausa |
| 2.8 O robô de testes e o mapa de calor 3D | **Parte existe** (o percurso do FPS do PS2 anda pela grade das salas) | **Novo (52a):** o robô que anda sozinho por todas as salas nas duas engines (colisão, spawns, interações) e o mapa de calor desenhado no viewport do Studio |
| 3 O jogo online, o lobby de 25 salas e a música | **Em andamento** (item 50, sessão própria) | As regras novas do pedido (o orçamento do IOP, o envio juntado no SIF a cada 3 ou 4 quadros, 20 Hz ou 15 Hz, 16 a 48 KB/s, o ping colorido, a música do lobby e a compensação de 500 ms) foram passadas à sessão. **Não entra:** o servidor fixo em São Paulo (decisão do usuário em 2026-10-17: só o PC e a rede local; o mesmo servidor pode rodar num lugar fixo depois, sem mudar o código). **Não dá para medir:** a CPU do IOP de dentro do jogo (só estimar) |
| 4 As DTs 101 a 107 e o 2D | **Em andamento ou feito** | DT-101, 102, 103 e 105: sessão própria. DT-104: feita (16/10). DT-106: sessão dos formatos. DT-107: só o console responde. A camada 2D já existe (43g); a tela do lobby vai com o item 50 |
| 5 Um jogo de PS2 completo | **Já existe** (O Farol da Ilha Cinza, 48e) | O modo online entra nele pelo 50f; os personagens humanos feitos pela IA, pela sessão dos humanos |
| 6 As 14 áreas de autotestes | **12 já existem** com outros nomes (48f) | Os nomes não são trocados (o gate e a auditoria dependem deles). Entram só as áreas das coisas novas: a rede, o lobby e o caos da rede (com o 50) e o robô de testes (52a) |
| 7 O protocolo final | **Já existe** com os comandos reais | Não existe `Ps1EngineStudio.sln`: o equivalente é o `verify.py all`, o `ps1cli ps2 iso-teste` e o `ps1cli ps2 build|iso|run --disco`. "Pronto para o console" só depois do teste no console (DT-94) |

## A ordem (as sessões do item 52)

- **52a:** a oclusão de ambiente e o rebote de cor (2.1) + o robô de testes e o mapa de calor (2.8).
- **52b:** o lip-sync (2.2) + o som abafado e o reverb pela sala (2.6).
- **52c:** os scripts visuais por nós (2.3) + a porta que recorta a parede (2.4).
- **52d:** a mistura de animações e a inclinação (2.5) + a câmera e o modo foto (2.7).

Cada parte só fica pronta com o autoteste no console certo (PS1 no DuckStation, PS2 no Play!/PCSX2), o gate aprovado e
a regra do FPS mantida (o percurso do Farol >= 58 fps). O que custar tempo de quadro demais num console fica desligável
e é medido antes.
